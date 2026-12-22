using Ssit.CrossX2.Framework.Audio;
using Ssit.CrossX2.Framework.Content;

namespace Ssit.CrossX2.Framework.Games.Audio;

public class ContextSoundContainer(IContentManager contentManager,  ContextSoundContainer.Parameters parameters, ISoundListener listener = null)
    : IDisposable
{
    public class Parameters
    {
        public ISoundEmitter Emitter;
    }

    private readonly Dictionary<(string, int), (ISoundEffectInstance, float, float)> _instances = new();
    private readonly List<ResourceHandle<ISoundEffect>> _sounds = new();
    private readonly HashSet<string> _activeLoops = new();

    /// <summary>
    /// When true, looped sounds don't play. Loops requested meanwhile are remembered and start when unmuted.
    /// </summary>
    public bool LoopsMuted
    {
        get;
        set
        {
            if (field == value) return;
            field = value;

            if (value)
            {
                foreach (var name in _activeLoops)
                {
                    if (_instances.TryGetValue((name, -1), out var instance))
                    {
                        instance.Item1.Stop();
                    }
                }
            }
            else
            {
                ResumeLoops();
            }
        }
    }

    public ContextSoundContainer RegisterSound(string name, string path, float volume = 1, float pitch = 1)
    {
        return RegisterSound(name, -1, path, volume, pitch);
    }

    public ContextSoundContainer RegisterSound(string name, int material, string path, float volume = 1, float pitch = 1)
    {
        var sound = contentManager.Get<ISoundEffect>(path);
        var instance = sound.Resource.CreateInstance();

        instance.Parameters = new SoundParameters
        {
            Volume = 1,
            Pitch = 1
        };
        instance.Emitter = parameters.Emitter;
        instance.Listener = listener;

        _sounds.Add(sound);
        _instances.Add((name, material), (instance, volume, pitch));
        return this;
    }

    public void PlayLoop(string name)
    {
        if (!_instances.TryGetValue((name, -1), out var instance))
        {
            return;
        }

        _activeLoops.Add(name);

        if (LoopsMuted)
        {
            return;
        }

        if (!instance.Item1.IsPlaying)
        {
            instance.Item1.Play(true);
        }
    }

    public void StopLoop(string name)
    {
        if (!_instances.TryGetValue((name, -1), out var instance))
        {
            return;
        }

        _activeLoops.Remove(name);
        instance.Item1.Stop();
    }

    /// <summary>
    /// Plays the sound registered for the <paramref name="material"/> (index, -1 - none) or, if there is none,
    /// the one registered without a material.
    /// </summary>
    public void Play(string name, int material = -1, float volume = 1, float pitch = 1, bool dontStop = false)
    {
        if (!_instances.TryGetValue((name, material), out var instance))
        {
            if (!_instances.TryGetValue((name, -1), out instance))
            {
                return;
            }
        }

        if (instance.Item1.IsPlaying)
        {
            if (dontStop)
                return;

            instance.Item1.Stop();
        }

        instance.Item1.Parameters = new SoundParameters
        {
            Volume = instance.Item2 * volume,
            Pitch = instance.Item3 * pitch
        };

        instance.Item1.Play();
    }
    
    public void Dispose()
    {
        foreach (var instance in _instances)
        {
            instance.Value.Item1.Dispose();
        }
        _instances.Clear();
        _activeLoops.Clear();
        
        foreach (var sound in _sounds)
        {
            sound.Dispose();
        }
        _sounds.Clear();
    }

    public void StopAll()
    {
        foreach (var instance in _instances)
        {
            instance.Value.Item1.Stop();
        }

        _activeLoops.Clear();
    }

    /// <summary>
    /// Stops all sounds but remembers which loops were playing, so <see cref="ResumeLoops"/> can restart them.
    /// </summary>
    public void Suspend()
    {
        foreach (var instance in _instances)
        {
            instance.Value.Item1.Stop();
        }
    }

    /// <summary>
    /// Restarts the loops that were playing when <see cref="Suspend"/> was called.
    /// </summary>
    public void ResumeLoops()
    {
        if (LoopsMuted)
        {
            return;
        }

        foreach (var name in _activeLoops)
        {
            if (_instances.TryGetValue((name, -1), out var instance) && !instance.Item1.IsPlaying)
            {
                instance.Item1.Play(true);
            }
        }
    }
}