using System.Globalization;
using System.IO.Compression;
using System.Xml;
using WinTv.Models;

namespace WinTv.Services;

/// <summary>Guia de programação já carregado e indexado por canal.</summary>
public sealed class EpgData
{
    public static readonly EpgData Empty = new(new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase));

    private readonly Dictionary<string, List<EpgProgram>> _byChannel;
    private readonly Dictionary<string, string> _nameToId;

    public EpgData(Dictionary<string, List<EpgProgram>> byChannel, Dictionary<string, string> nameToId)
    {
        _byChannel = byChannel;
        _nameToId = nameToId;
    }

    public bool IsEmpty => _byChannel.Count == 0;
    public int ChannelCount => _byChannel.Count;

    /// <summary>Encontra a programação de um canal pelo identificador do guia ou, na falta dele, pelo nome.</summary>
    public IReadOnlyList<EpgProgram>? Find(Channel channel)
    {
        if (IsEmpty || !channel.IsLive)
            return null;

        if (!string.IsNullOrEmpty(channel.EpgId) && _byChannel.TryGetValue(channel.EpgId, out var list))
            return list;

        foreach (var name in new[] { channel.TvgName, channel.Name })
        {
            if (string.IsNullOrWhiteSpace(name))
                continue;
            if (_byChannel.TryGetValue(name, out list))
                return list;
            if (_nameToId.TryGetValue(Normalize(name), out var id) && _byChannel.TryGetValue(id, out list))
                return list;
        }
        return null;
    }

    internal static string Normalize(string name)
    {
        Span<char> buffer = stackalloc char[Math.Min(name.Length, 256)];
        var n = 0;
        foreach (var c in name.Normalize(System.Text.NormalizationForm.FormD))
        {
            if (n >= buffer.Length)
                break;
            if (char.IsLetterOrDigit(c))
                buffer[n++] = char.ToLowerInvariant(c);
        }
        return new string(buffer[..n]);
    }
}

public static class EpgService
{
    /// <summary>Quanto do passado e do futuro manter em memória.</summary>
    private static readonly TimeSpan KeepPast = TimeSpan.FromHours(3);
    private static readonly TimeSpan KeepFuture = TimeSpan.FromDays(4);

    public static async Task<EpgData> LoadAsync(string location, string? userAgent, CancellationToken ct)
    {
        await using var raw = await Http.OpenAsync(location, userAgent, ct).ConfigureAwait(false);
        await using var buffered = new BufferedStream(raw, 1 << 16);
        var stream = await MaybeDecompressAsync(buffered, ct).ConfigureAwait(false);
        await using var _ = stream;
        return await Task.Run(() => Parse(stream, ct), ct).ConfigureAwait(false);
    }

    private static async Task<Stream> MaybeDecompressAsync(BufferedStream stream, CancellationToken ct)
    {
        // Lê os dois primeiros bytes para detectar gzip sem depender da extensão ou do cabeçalho HTTP.
        var header = new byte[2];
        var read = 0;
        while (read < 2)
        {
            var n = await stream.ReadAsync(header.AsMemory(read, 2 - read), ct).ConfigureAwait(false);
            if (n == 0)
                break;
            read += n;
        }
        Stream combined = new PrefixStream(header.AsMemory(0, read), stream);
        if (read == 2 && header[0] == 0x1f && header[1] == 0x8b)
            combined = new GZipStream(combined, CompressionMode.Decompress);
        return combined;
    }

    private static EpgData Parse(Stream stream, CancellationToken ct)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = true,
            CheckCharacters = false,
        };

        var now = DateTimeOffset.Now;
        var minStop = now - KeepPast;
        var maxStart = now + KeepFuture;

        var byChannel = new Dictionary<string, List<EpgProgram>>(StringComparer.OrdinalIgnoreCase);
        var nameToId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var count = 0;

        using var reader = XmlReader.Create(stream, settings);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
                continue;

            if (reader.Name == "channel")
            {
                var id = reader.GetAttribute("id");
                if (string.IsNullOrEmpty(id) || reader.IsEmptyElement)
                    continue;
                using var sub = reader.ReadSubtree();
                sub.Read();
                sub.Read();
                while (!sub.EOF)
                {
                    if (sub.NodeType == XmlNodeType.Element && sub.Name == "display-name")
                    {
                        var key = EpgData.Normalize(sub.ReadElementContentAsString());
                        if (key.Length > 0)
                            nameToId.TryAdd(key, id);
                        continue;
                    }
                    sub.Read();
                }
            }
            else if (reader.Name == "programme")
            {
                if ((++count & 0x3FF) == 0)
                    ct.ThrowIfCancellationRequested();

                var channelId = reader.GetAttribute("channel");
                var start = ParseTime(reader.GetAttribute("start"));
                var stop = ParseTime(reader.GetAttribute("stop"));
                if (string.IsNullOrEmpty(channelId) || start is null || reader.IsEmptyElement)
                    continue;

                string? title = null, desc = null;
                using (var sub = reader.ReadSubtree())
                {
                    sub.Read();
                    sub.Read();
                    while (!sub.EOF)
                    {
                        if (sub.NodeType == XmlNodeType.Element && sub.Name == "title" && title is null)
                        {
                            title = sub.ReadElementContentAsString().Trim();
                            continue;
                        }
                        if (sub.NodeType == XmlNodeType.Element && sub.Name == "desc" && desc is null)
                        {
                            desc = sub.ReadElementContentAsString().Trim();
                            continue;
                        }
                        sub.Read();
                    }
                }

                var stopValue = stop ?? start.Value.AddHours(1);
                if (stopValue < minStop || start > maxStart || string.IsNullOrEmpty(title))
                    continue;

                if (!byChannel.TryGetValue(channelId, out var list))
                    byChannel[channelId] = list = new List<EpgProgram>();
                list.Add(new EpgProgram
                {
                    Start = start.Value,
                    Stop = stopValue,
                    Title = title,
                    Description = string.IsNullOrEmpty(desc) ? null : desc,
                });
            }
        }

        foreach (var list in byChannel.Values)
            list.Sort((a, b) => a.Start.CompareTo(b.Start));

        return new EpgData(byChannel, nameToId);
    }

    /// <summary>Converte datas XMLTV como "20240131203000 +0000".</summary>
    internal static DateTimeOffset? ParseTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        value = value.Trim();
        var digits = 0;
        while (digits < value.Length && char.IsDigit(value[digits]))
            digits++;
        if (digits < 12)
            return null;

        var main = value[..Math.Min(digits, 14)].PadRight(14, '0');
        if (!DateTime.TryParseExact(main, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return null;

        var offset = TimeSpan.Zero;
        var rest = value[digits..].Trim();
        if (rest.Length >= 5 && (rest[0] == '+' || rest[0] == '-') &&
            int.TryParse(rest.AsSpan(1, 2), out var hh) && int.TryParse(rest.AsSpan(3, 2), out var mm))
        {
            offset = new TimeSpan(hh, mm, 0);
            if (rest[0] == '-')
                offset = -offset;
        }
        try
        {
            return new DateTimeOffset(dt, offset);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Recoloca bytes já lidos na frente de um fluxo.</summary>
    private sealed class PrefixStream : Stream
    {
        private readonly ReadOnlyMemory<byte> _prefix;
        private readonly Stream _inner;
        private int _pos;

        public PrefixStream(ReadOnlyMemory<byte> prefix, Stream inner)
        {
            _prefix = prefix;
            _inner = inner;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_pos < _prefix.Length)
            {
                var n = Math.Min(buffer.Length, _prefix.Length - _pos);
                _prefix.Span.Slice(_pos, n).CopyTo(buffer);
                _pos += n;
                return n;
            }
            return _inner.Read(buffer);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
