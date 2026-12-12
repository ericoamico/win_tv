using LibVLCSharp.Shared;

namespace WinTv.Services;

public enum PlaybackState
{
    Idle,
    Opening,
    Buffering,
    Playing,
    Paused,
    Stopped,
    Ended,
    Error,
}

/// <summary>Envolve o LibVLC. Todas as chamadas que podem bloquear são feitas fora da thread da interface.</summary>
public sealed class PlayerService : IDisposable
{
    private readonly LibVLC _libVlc;
    private Media? _currentMedia;
    private int _generation;

    public MediaPlayer MediaPlayer { get; }

    /// <summary>Disparado em uma thread do LibVLC; quem assina deve repassar para a interface.</summary>
    public event Action<PlaybackState>? StateChanged;

    public PlayerService()
    {
        Core.Initialize();
        _libVlc = new LibVLC("--no-video-title-show", "--no-osd", "--no-snapshot-preview", "--quiet");
        MediaPlayer = new MediaPlayer(_libVlc)
        {
            EnableHardwareDecoding = true,
            EnableKeyInput = false,
            EnableMouseInput = false,
        };

        MediaPlayer.Opening += (_, _) => Raise(PlaybackState.Opening);
        MediaPlayer.Buffering += (_, e) => { if (e.Cache < 100f) Raise(PlaybackState.Buffering); };
        MediaPlayer.Playing += (_, _) => Raise(PlaybackState.Playing);
        MediaPlayer.Paused += (_, _) => Raise(PlaybackState.Paused);
        MediaPlayer.Stopped += (_, _) => Raise(PlaybackState.Stopped);
        MediaPlayer.EndReached += (_, _) => Raise(PlaybackState.Ended);
        MediaPlayer.EncounteredError += (_, _) => Raise(PlaybackState.Error);
    }

    private void Raise(PlaybackState state) => StateChanged?.Invoke(state);

    public Task PlayAsync(string url, string? userAgent, bool isLive)
    {
        var generation = Interlocked.Increment(ref _generation);
        return Task.Run(() =>
        {
            if (generation != Volatile.Read(ref _generation))
                return;

            var media = new Media(_libVlc, new Uri(url));
            media.AddOption(":http-user-agent=" + (string.IsNullOrWhiteSpace(userAgent) ? Http.DefaultUserAgent : userAgent));
            media.AddOption(isLive ? ":network-caching=2000" : ":network-caching=3000");
            media.AddOption(":http-reconnect");

            lock (this)
            {
                if (generation != Volatile.Read(ref _generation))
                {
                    media.Dispose();
                    return;
                }
                MediaPlayer.Play(media);
                _currentMedia?.Dispose();
                _currentMedia = media;
            }
        });
    }

    public Task StopAsync()
    {
        Interlocked.Increment(ref _generation);
        return Task.Run(() =>
        {
            lock (this)
            {
                MediaPlayer.Stop();
            }
        });
    }

    public void TogglePause()
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            lock (this)
            {
                if (MediaPlayer.CanPause)
                    MediaPlayer.Pause();
                else if (!MediaPlayer.IsPlaying && _currentMedia is not null)
                    MediaPlayer.Play();
            }
        });
    }

    public void SetVolume(int volume) =>
        ThreadPool.QueueUserWorkItem(_ => MediaPlayer.Volume = Math.Clamp(volume, 0, 100));

    public void SetMute(bool mute) =>
        ThreadPool.QueueUserWorkItem(_ => MediaPlayer.Mute = mute);

    public void Dispose()
    {
        try
        {
            MediaPlayer.Stop();
        }
        catch
        {
            // Ignorado ao fechar o programa.
        }
        MediaPlayer.Dispose();
        _currentMedia?.Dispose();
        _libVlc.Dispose();
    }
}
