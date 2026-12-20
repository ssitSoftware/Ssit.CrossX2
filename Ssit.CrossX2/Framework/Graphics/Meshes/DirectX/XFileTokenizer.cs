using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Ssit.CrossX2.Framework.Graphics.Meshes.DirectX;

internal enum XTokenKind
{
    End,
    /// <summary>Identifier (text) or name token (binary). In text files numbers are words too.</summary>
    Word,
    /// <summary>Quoted string.</summary>
    String,
    /// <summary>Number from a binary integer or float list.</summary>
    Number,
    OpenBrace,
    CloseBrace,
    Guid,
}

internal readonly record struct XToken(XTokenKind Kind, string Text, double Number)
{
    public bool IsName => Kind is XTokenKind.Word or XTokenKind.String;

    /// <summary>
    /// True for a text-file word that is a number (stray data rather than an object name).
    /// </summary>
    public bool IsNumericWord => Kind == XTokenKind.Word && Text.Length > 0 &&
                                 (char.IsAsciiDigit(Text[0]) || Text[0] is '-' or '+' or '.');
}

/// <summary>
/// Splits a DirectX .x file (text, binary, or either one MSZip compressed) into one token stream.
/// Separators (<c>;</c> and <c>,</c>) are dropped: .x data is positional, the parser reads the values it expects.
/// </summary>
internal sealed class XFileTokenizer
{
    private const int HeaderSize = 16;
    private const int MsZipWindow = 32 * 1024;

    // Binary format token codes.
    private const ushort TokenName = 1;
    private const ushort TokenString = 2;
    private const ushort TokenInteger = 3;
    private const ushort TokenGuid = 5;
    private const ushort TokenIntegerList = 6;
    private const ushort TokenFloatList = 7;
    private const ushort TokenOpenBrace = 10;
    private const ushort TokenCloseBrace = 11;
    private const ushort TokenTemplate = 31;

    private readonly byte[] _data;
    private readonly bool _binary;
    private readonly int _floatSize;
    private int _position;

    // Binary integer/float list being read element by element.
    private int _listRemaining;
    private bool _listIsFloat;

    private XToken? _peeked;

    private XFileTokenizer(byte[] data, int start, bool binary, int floatSize)
    {
        _data = data;
        _position = start;
        _binary = binary;
        _floatSize = floatSize;
    }

    /// <summary>
    /// Checks the "xof " signature of a file.
    /// </summary>
    public static bool IsXFile(ReadOnlySpan<byte> data) =>
        data.Length >= HeaderSize && data[0] == 'x' && data[1] == 'o' && data[2] == 'f' && data[3] == ' ';

    public static XFileTokenizer Create(byte[] data, string path)
    {
        if (!IsXFile(data))
            throw new InvalidDataException($"X file '{path}': missing 'xof ' header.");

        var format = Encoding.ASCII.GetString(data, 8, 4);
        var floatBits = Encoding.ASCII.GetString(data, 12, 4);

        var floatSize = floatBits switch
        {
            "0032" => 4,
            "0064" => 8,
            _ => throw new NotSupportedException($"X file '{path}': float size '{floatBits}' is not supported.")
        };

        return format switch
        {
            "txt " => new XFileTokenizer(data, HeaderSize, false, floatSize),
            "bin " => new XFileTokenizer(data, HeaderSize, true, floatSize),
            "tzip" => new XFileTokenizer(DecompressMsZip(data, path), 0, false, floatSize),
            "bzip" => new XFileTokenizer(DecompressMsZip(data, path), 0, true, floatSize),
            _ => throw new NotSupportedException($"X file '{path}': format '{format}' is not supported.")
        };
    }

    public XToken Peek() => _peeked ??= ReadToken();

    public XToken Next()
    {
        if (_peeked is { } token)
        {
            _peeked = null;
            return token;
        }

        return ReadToken();
    }

    public int ReadInt()
    {
        var token = Next();

        return token.Kind switch
        {
            XTokenKind.Number => checked((int)token.Number),
            XTokenKind.Word when int.TryParse(token.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) => value,
            _ => throw Unexpected(token, "an integer")
        };
    }

    public float ReadFloat()
    {
        var token = Next();

        if (token.Kind == XTokenKind.Number)
            return (float)token.Number;

        if (token.Kind == XTokenKind.Word)
        {
            if (double.TryParse(token.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                return (float)value;

            // MSVC prints NaN/infinity as 1.#QNAN0, -1.#IND00, 1.#INF00; treat them as 0.
            if (token.Text.Contains('#'))
                return 0f;
        }

        throw Unexpected(token, "a number");
    }

    /// <summary>
    /// Reads a string value; unquoted words are accepted too (some exporters omit the quotes).
    /// </summary>
    public string ReadString()
    {
        var token = Next();
        return token.IsName ? token.Text : throw Unexpected(token, "a string");
    }

    public InvalidDataException Unexpected(XToken token, string expected) =>
        new($"expected {expected}, found {Describe(token)} at byte {_position}.");

    private static string Describe(XToken token) => token.Kind switch
    {
        XTokenKind.End => "the end of the file",
        XTokenKind.OpenBrace => "'{'",
        XTokenKind.CloseBrace => "'}'",
        XTokenKind.Number => token.Number.ToString(CultureInfo.InvariantCulture),
        XTokenKind.Guid => "a GUID",
        _ => $"'{token.Text}'"
    };

    private XToken ReadToken() => _binary ? ReadBinaryToken() : ReadTextToken();

    // ---------------------------------------------------------------- text format

    private XToken ReadTextToken()
    {
        var data = _data;

        while (_position < data.Length)
        {
            var c = data[_position];

            if (c is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)';' or (byte)',' or 0)
            {
                _position++;
                continue;
            }

            // Comments run to the end of the line.
            if (c == '#' || (c == '/' && _position + 1 < data.Length && data[_position + 1] == '/'))
            {
                while (_position < data.Length && data[_position] != '\n')
                    _position++;
                continue;
            }

            switch (c)
            {
                case (byte)'{':
                    _position++;
                    return new XToken(XTokenKind.OpenBrace, null, 0);

                case (byte)'}':
                    _position++;
                    return new XToken(XTokenKind.CloseBrace, null, 0);

                case (byte)'"':
                {
                    var start = ++_position;
                    while (_position < data.Length && data[_position] != '"')
                        _position++;

                    var text = Encoding.Latin1.GetString(data, start, _position - start);
                    _position = Math.Min(_position + 1, data.Length);
                    return new XToken(XTokenKind.String, text, 0);
                }

                case (byte)'<':
                {
                    while (_position < data.Length && data[_position] != '>')
                        _position++;

                    _position = Math.Min(_position + 1, data.Length);
                    return new XToken(XTokenKind.Guid, null, 0);
                }

                default:
                {
                    var start = _position;

                    while (_position < data.Length && !IsTextDelimiter(data[_position]))
                        _position++;

                    return new XToken(XTokenKind.Word, Encoding.Latin1.GetString(data, start, _position - start), 0);
                }
            }
        }

        return new XToken(XTokenKind.End, null, 0);
    }

    private static bool IsTextDelimiter(byte c) =>
        c is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)';' or (byte)',' or (byte)'{' or (byte)'}' or (byte)'"' or (byte)'<' or 0;

    // ---------------------------------------------------------------- binary format

    private XToken ReadBinaryToken()
    {
        while (true)
        {
            if (_listRemaining > 0)
            {
                _listRemaining--;

                if (!_listIsFloat)
                    return new XToken(XTokenKind.Number, null, ReadUInt32());

                if (_floatSize == 8)
                {
                    Require(8);
                    var d = BinaryPrimitives.ReadDoubleLittleEndian(_data.AsSpan(_position));
                    _position += 8;
                    return new XToken(XTokenKind.Number, null, d);
                }

                Require(4);
                var f = BinaryPrimitives.ReadSingleLittleEndian(_data.AsSpan(_position));
                _position += 4;
                return new XToken(XTokenKind.Number, null, f);
            }

            if (_position + 2 > _data.Length)
                return new XToken(XTokenKind.End, null, 0);

            var code = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(_position));
            _position += 2;

            switch (code)
            {
                case TokenName:
                    return new XToken(XTokenKind.Word, ReadBinaryText(), 0);

                case TokenString:
                {
                    var text = ReadBinaryText();
                    // A string is terminated by a separator token (semicolon or comma).
                    Require(2);
                    _position += 2;
                    return new XToken(XTokenKind.String, text, 0);
                }

                case TokenInteger:
                    return new XToken(XTokenKind.Number, null, ReadUInt32());

                case TokenGuid:
                    Require(16);
                    _position += 16;
                    return new XToken(XTokenKind.Guid, null, 0);

                case TokenIntegerList:
                case TokenFloatList:
                {
                    var count = ReadUInt32();
                    var size = code == TokenFloatList ? _floatSize : 4;

                    if (count > (uint)((_data.Length - _position) / size))
                        throw new InvalidDataException("binary list exceeds the file length.");

                    _listRemaining = (int)count;
                    _listIsFloat = code == TokenFloatList;
                    continue;
                }

                case TokenOpenBrace:
                    return new XToken(XTokenKind.OpenBrace, null, 0);

                case TokenCloseBrace:
                    return new XToken(XTokenKind.CloseBrace, null, 0);

                case TokenTemplate:
                    return new XToken(XTokenKind.Word, "template", 0);

                // Parentheses, brackets, angles, dot, comma, semicolon: separators without payload.
                case >= 12 and <= 20:
                    continue;

                // Primitive type keywords (WORD ... ARRAY) only appear inside templates, which are skipped.
                case >= 40 and <= 53:
                    return new XToken(XTokenKind.Word, "#type", 0);

                default:
                    throw new InvalidDataException($"unknown binary token {code} at byte {_position - 2}.");
            }
        }
    }

    private string ReadBinaryText()
    {
        var length = ReadUInt32();

        if (length > (uint)(_data.Length - _position))
            throw new InvalidDataException("binary string exceeds the file length.");

        var text = Encoding.Latin1.GetString(_data, _position, (int)length);
        _position += (int)length;
        return text;
    }

    private uint ReadUInt32()
    {
        Require(4);
        var value = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(_position));
        _position += 4;
        return value;
    }

    private void Require(int bytes)
    {
        if (_position + bytes > _data.Length)
            throw new InvalidDataException("unexpected end of binary data.");
    }

    // ---------------------------------------------------------------- MSZip

    /// <summary>
    /// Decompresses the body of a "tzip"/"bzip" file. After the 16-byte header comes a DWORD with the decompressed
    /// size (header included), then blocks: WORD decompressed size, WORD compressed size, "CK" and raw deflate data.
    /// Each block may refer back into the previous 32 KB of output (MSZip keeps the history across blocks).
    /// </summary>
    private static byte[] DecompressMsZip(byte[] data, string path)
    {
        if (data.Length < HeaderSize + 4)
            throw new InvalidDataException($"X file '{path}': compressed file is too short.");

        var totalSize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(HeaderSize));
        var expectedBody = totalSize > HeaderSize ? (int)Math.Min(totalSize - HeaderSize, int.MaxValue) : 0;

        var output = new MemoryStream(expectedBody);
        var position = HeaderSize + 4;

        while (position + 4 <= data.Length)
        {
            var first = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position));
            var second = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position + 2));
            position += 4;

            if (position + 2 > data.Length || data[position] != 'C' || data[position + 1] != 'K')
                throw new InvalidDataException($"X file '{path}': MSZip block without 'CK' signature at byte {position}.");

            var blockLength = FindBlockLength(data, position, second, first)
                              ?? throw new InvalidDataException($"X file '{path}': cannot find the end of the MSZip block at byte {position}.");

            InflateBlock(data, position + 2, blockLength - 2, output);
            position += blockLength;
        }

        if (output.Length < expectedBody)
            throw new InvalidDataException($"X file '{path}': decompressed {output.Length} bytes, expected {expectedBody}.");

        return output.ToArray();
    }

    /// <summary>
    /// Length of the block starting at "CK" (signature included). The size words are not documented consistently,
    /// so the candidates are checked: the right one ends exactly at the file end or at the next block's "CK".
    /// </summary>
    private static int? FindBlockLength(byte[] data, int blockStart, int compressedSize, int otherSize)
    {
        foreach (var candidate in (ReadOnlySpan<int>)[compressedSize, compressedSize + 2, otherSize, otherSize + 2])
        {
            if (candidate < 2)
                continue;

            var next = blockStart + candidate;

            if (next == data.Length)
                return candidate;

            if (next + 6 <= data.Length && data[next + 4] == 'C' && data[next + 5] == 'K')
                return candidate;
        }

        return null;
    }

    /// <summary>
    /// Inflates one MSZip block with the previous output as history. DeflateStream has no preset dictionary, so the
    /// history is fed in front of the block as a stored (uncompressed) deflate block and cut off the result again.
    /// </summary>
    private static void InflateBlock(byte[] data, int offset, int length, MemoryStream output)
    {
        var historyLength = (int)Math.Min(output.Length, MsZipWindow);

        var input = new byte[5 + historyLength + length];

        // Stored block header: BFINAL = 0, BTYPE = 00, then LEN and its one's complement.
        input[0] = 0;
        input[1] = (byte)historyLength;
        input[2] = (byte)(historyLength >> 8);
        input[3] = (byte)~historyLength;
        input[4] = (byte)(~historyLength >> 8);

        Buffer.BlockCopy(output.GetBuffer(), (int)output.Length - historyLength, input, 5, historyLength);
        Buffer.BlockCopy(data, offset, input, 5 + historyLength, length);

        using var inflated = new MemoryStream(historyLength + MsZipWindow);
        using (var deflate = new DeflateStream(new MemoryStream(input), CompressionMode.Decompress))
        {
            deflate.CopyTo(inflated);
        }

        if (inflated.Length < historyLength)
            throw new InvalidDataException("X file: MSZip block is corrupt.");

        output.Write(inflated.GetBuffer(), historyLength, (int)inflated.Length - historyLength);
    }
}
