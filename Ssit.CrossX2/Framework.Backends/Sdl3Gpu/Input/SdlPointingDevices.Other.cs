using System.Numerics;
using SDL;
using Ssit.CrossX2.Framework.Input;
using Ssit.CrossX2.Framework.Input.Internal;
using static SDL.SDL3;
using static SDL.SDL3_image;

#if !IOS && !ANDROID

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Input;

internal partial class SdlPointingDevices
{
    private SdlHandle<SDL_Cursor> _cursor = SdlHandle<SDL_Cursor>.Empty;

    private SdlPointingDevices()
    {
    }

    private void ProcessTouch()
    {
    }

    private unsafe void AnalyzeMouse()
    {
        if ((Mode & (PointingDevicesMode.AutoHideMouse | PointingDevicesMode.Mouse)) != 0)
        {
            float x, y;
            var state = SDL_GetMouseState(&x, &y);
            var focus = SDL_GetMouseFocus();
            var position = new Vector2(x, y);

            var leftButtonState = ButtonState.FromStates(state.HasFlag(SDL_MouseButtonFlags.SDL_BUTTON_LMASK),
                _previousFlags.HasFlag(SDL_MouseButtonFlags.SDL_BUTTON_LMASK));

            var rightButtonState = ButtonState.FromStates(state.HasFlag(SDL_MouseButtonFlags.SDL_BUTTON_RMASK),
                _previousFlags.HasFlag(SDL_MouseButtonFlags.SDL_BUTTON_RMASK));

            var middleButtonState = ButtonState.FromStates(state.HasFlag(SDL_MouseButtonFlags.SDL_BUTTON_MMASK),
                _previousFlags.HasFlag(SDL_MouseButtonFlags.SDL_BUTTON_MMASK));

            var moved = Math.Abs(_previousMousePosition.X - x) > float.Epsilon ||
                        Math.Abs(_previousMousePosition.Y - y) > float.Epsilon;

            ProcessButton(leftButtonState, MouseButtons.Left, moved, position);
            ProcessButton(rightButtonState, MouseButtons.Right, moved, position);
            ProcessButton(middleButtonState, MouseButtons.Middle, moved, position);
            
            _previousFlags = state;
            _previousMousePosition = position;
        
            UpdateHoverPosition(focus is null ? null : _previousMousePosition);
            
            if (_mouseInWindowLocked != LockMouseInWindow)
            {
                SDL_SetWindowMouseGrab(_windowHandle.Pointer, LockMouseInWindow);
                _mouseInWindowLocked = LockMouseInWindow;
            }
        }
    }

    public override unsafe void SetCursor(Stream image, int scale, Vector2 hotSpot)
    {
        if (!BitOperations.IsPow2(scale))
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale has to be a power of two.");

        // The same image in all the sizes, each one half of the previous. SDL takes the smallest one as the size of the cursor, and
        // the bigger ones for the screens with a higher density.
        var sizes = new List<SdlHandle<SDL_Surface>> { new(LoadSurface(image)) };

        try
        {
            for (var size = scale; size > 1; size /= 2)
            {
                sizes.Add(new(CreateHalfSize(sizes[^1].Pointer)));
            }

            var smallest = sizes[^1].Pointer;

            for (var i = sizes.Count - 2; i >= 0; i--)
            {
                if (!SDL_AddSurfaceAlternateImage(smallest, sizes[i].Pointer))
                    throw new InvalidOperationException($"SDL_AddSurfaceAlternateImage failed: {SDL_GetError()}");
            }

            // Windows keeps the smallest size on every screen without it. macOS always follows the density.
            SDL_SetHint(SDL_HINT_MOUSE_DPI_SCALE_CURSORS, "1");

            var cursor = SDL_CreateColorCursor(smallest, (int)hotSpot.X / scale, (int)hotSpot.Y / scale);

            if (cursor == null)
                throw new InvalidOperationException($"SDL_CreateColorCursor failed: {SDL_GetError()}");

            SDL_SetCursor(cursor);

            // The one that is replaced, null when it is the system one. SDL frees the last one when the app ends.
            SDL_DestroyCursor(_cursor.Pointer);
            _cursor = new(cursor);
        }
        finally
        {
            foreach (var size in sizes)
            {
                SDL_DestroySurface(size.Pointer);
            }
        }
    }

    private static unsafe SDL_Surface* LoadSurface(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);

        SDL_Surface* loaded;

        fixed (byte* bytes = buffer.ToArray())
        {
            loaded = IMG_Load_IO(SDL_IOFromConstMem((IntPtr)bytes, (nuint)buffer.Length), true);
        }

        if (loaded == null)
            throw new InvalidOperationException($"IMG_Load_IO failed: {SDL_GetError()}");

        var surface = SDL_ConvertSurface(loaded, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888);
        SDL_DestroySurface(loaded);

        if (surface == null)
            throw new InvalidOperationException($"SDL_ConvertSurface failed: {SDL_GetError()}");

        return surface;
    }

    /// <summary>
    /// Makes an image two times smaller. Every pixel is an average of four, in which the more transparent ones count less, so the
    /// invisible color of the transparent places doesn't leak to the edges. SDL_ScaleSurface would mix it in.
    /// </summary>
    private static unsafe SDL_Surface* CreateHalfSize(SDL_Surface* source)
    {
        var result = SDL_CreateSurface(source->w / 2, source->h / 2, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888);

        if (result == null)
            throw new InvalidOperationException($"SDL_CreateSurface failed: {SDL_GetError()}");

        for (var y = 0; y < result->h; y++)
        {
            var from = (byte*)source->pixels + y * 2 * source->pitch;
            var to = (byte*)result->pixels + y * result->pitch;

            for (var x = 0; x < result->w; x++, from += 8, to += 4)
            {
                // Bytes are red, green, blue and alpha.
                byte* a = from, b = from + 4, c = from + source->pitch, d = c + 4;
                var alpha = a[3] + b[3] + c[3] + d[3];

                for (var i = 0; i < 3 && alpha > 0; i++)
                {
                    to[i] = (byte)((a[i] * a[3] + b[i] * b[3] + c[i] * c[3] + d[i] * d[3] + alpha / 2) / alpha);
                }

                to[3] = (byte)((alpha + 2) / 4);
            }
        }

        return result;
    }
}

#endif