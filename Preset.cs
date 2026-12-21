using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

record Look
{
    public string Accent { get; set; } = "#FFCB79";
    public string Surface { get; set; } = "#192F29";
    public string Ink { get; set; } = "#FFF3DC";
    public double Opacity { get; set; } = .88;
    public string Font { get; set; } = "Segoe UI";
    public double Radius { get; set; } = 36;
    public void Derive(string accent)
    {
        Accent = accent;
        var c = (Color)ColorConverter.ConvertFromString(accent);
        Surface = $"#{8 + c.R / 7:X2}{10 + c.G / 7:X2}{14 + c.B / 7:X2}";
        Ink = $"#{232 + c.R / 12:X2}{232 + c.G / 12:X2}{232 + c.B / 12:X2}";
    }
    public Look Snapshot() => new() { Accent=Accent, Surface=Surface, Ink=Ink, Font=Font, Opacity=Opacity, Radius=Radius };
}

sealed record Item
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public bool Locked { get; set; }
    public string StyleKey { get; set; } = "";
    public string Group { get; set; } = "";
    public string Caption { get; set; } = "Hello";
    public string Input { get; set; } = "";
    public string Tone { get; set; } = "Ink";
    public double Angle { get; set; }
    public double Value { get; set; } = .6;
    [System.Text.Json.Serialization.JsonIgnore] public Component Definition => Component.All[Kind];
    public Look? Style { get; set; }
    public string Variant { get; set; } = "Default";
    public bool AlbumColors { get; set; }
    public bool Gradient { get; set; } = true;
    public double Sensitivity { get; set; } = 1;
    public double Smoothing { get; set; } = .65;
    public double Thickness { get; set; } = 4;
    public double Gap { get; set; } = 3;
    public double GainHeight { get; set; } = .95;
    public int OffsetHours { get; set; }
    public int? OwnMinutes { get; set; }
    public required string Kind { get; init; }
    public bool Visible { get; set; } = true;
    public string Source { get; set; } = "";
    public string Mask { get; set; } = "Original";
    public double CropX { get; set; } = .5;
    public double CropY { get; set; } = .5;
    public double Zoom { get; set; } = 1;
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = .25;
    public double H { get; set; } = .25;
    [System.Text.Json.Serialization.JsonIgnore] public double Minimum => Kind is "Shape" or "Text" ? .015 : .05;
    public Rect Bounds(Rect work) => new(work.X + X * work.Width, work.Y + Y * work.Height, W * work.Width, H * work.Height);
}

sealed record Preset : Look
{
    public required int Version { get; init; }
    public required List<Item> Items { get; init; }
    public Dictionary<string,Look> Styles { get; init; } = new();
    public Look Resolve(Item i) => i.Style ?? Styles.GetValueOrDefault(i.StyleKey) ?? this;
    public int Minutes { get; set; } = 25;
    public bool Motion { get; set; } = true;
    public void ApplyTheme(Look source)
    {
        Accent=source.Accent; Surface=source.Surface; Ink=source.Ink;
        Opacity=source.Opacity; Radius=source.Radius; Font=source.Font;
    }

    public void ArrangeFrom(Preset source)
    {
        // ponytail: unrelated scenes have different IDs. Match remaining layers in type order.
        var available=source.Items.ToList();
        var matches=new Dictionary<Guid,Item>();
        foreach(bool exact in new[]{true,false})
        foreach(var item in Items.Where(i=>!matches.ContainsKey(i.Id)))
        {
            var target=available.FirstOrDefault(i=>i.Kind==item.Kind && (!exact||item.Id==i.Id));
            if(target==null)continue;
            matches[item.Id]=target;
            available.Remove(target);
            if(item.Locked)continue;
            item.X=target.X; item.Y=target.Y; item.W=target.W; item.H=target.H;
        }
    }

    public static readonly string[] Masks = ["Original", "Arch", "Organic", "Oval", "Rounded"];
    public Preset Copy() => this with { Styles=Styles.ToDictionary(x=>x.Key,x=>x.Value.Snapshot()), Items = Items.Select(i => i with { Style = i.Style?.Snapshot() }).ToList() };
    public static bool Hex(string? value) => value != null && Regex.IsMatch(value, @"\A#[0-9a-fA-F]{6}\z");

    static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool valid)
    {
        if (!valid) throw new InvalidDataException("Invalid layout, version, color or asset path.");
    }

    public static Preset Read(string path)
    {
        Require(new FileInfo(path).Length <= 128 * 1024);
        Preset p;
        try { p = JsonSerializer.Deserialize<Preset>(File.ReadAllText(path)) ?? throw new InvalidDataException(); }
        catch (JsonException ex) { throw new InvalidDataException("Invalid preset JSON.", ex); }
        static bool ValidLook(Look l) => Hex(l.Accent) && Hex(l.Surface) && Hex(l.Ink) &&
            l.Font is { Length: > 0 and < 100 } && !l.Font.Any(c => char.IsControl(c) || "/\\:#".Contains(c)) &&
            l.Opacity is >= 0 and <= 1 && l.Radius is >= 0 and <= 100;
        Require(p.Items is { Count: > 0 and <= 64 } && p.Items.All(i => i != null));
        if (p.Version == 1)
        {
            Require(p.Items.Select(i => i.Kind).Order(StringComparer.Ordinal).SequenceEqual(new[] { "Artwork", "Clock", "Companion", "Focus" }));
            p = p with { Version = 2 };
        }
        Require(p.Styles is {Count:<=64} && p.Styles.All(pair=>pair.Key.Length is >0 and <=32 &&
            !string.IsNullOrWhiteSpace(pair.Key) && !pair.Key.Any(char.IsControl) && pair.Value!=null && ValidLook(pair.Value)));
        Require(p.Version is 2 or 3 or 4 && ValidLook(p) && p.Minutes is >= 1 and <= 90 &&
            p.Items.Select(i => i.Id).Distinct().Count() == p.Items.Count);
        foreach (var i in p.Items)
        {
            Require(i.Id != Guid.Empty && i.Kind!=null && Component.All.ContainsKey(i.Kind) &&
                (i.Style == null || ValidLook(i.Style)) && i.OffsetHours is >= -23 and <= 23 &&
                i.OwnMinutes is null or >= 1 and <= 90);
            Require(i.Definition.Supports(i) && i.Angle is >= -180 and <=180 && i.Value is >=0 and <=1 &&
                i.Caption is {Length:<=160} && !i.Caption.Any(char.IsControl) && i.Tone is "Ink" or "Surface" or "Accent" &&
                i.Group!=null && Regex.IsMatch(i.Group,@"\A(?:[\w-]{1,32}(?:/[\w-]{1,32}){0,7})?\z") &&
                i.StyleKey!=null && (i.StyleKey=="" || p.Styles.ContainsKey(i.StyleKey)) &&
                i.Sensitivity is >= .1 and <= 4 && i.Smoothing is >= 0 and <= .95 &&
                i.Thickness is >= 1 and <= 18 && i.Gap is >= 0 and <= 18 && i.GainHeight is >= .1 and <= 1);
            Require(i.W >= i.Minimum && i.W <= 1 && i.H >= i.Minimum && i.H <= 1 && i.X >= 0 && i.Y >= 0 &&
                i.X + i.W <= 1.000001 && i.Y + i.H <= 1.000001 && i.Zoom is >= 1 and <= 4 &&
                i.CropX is >= 0 and <= 1 && i.CropY is >= 0 and <= 1 && Masks.Contains(i.Mask) && i.Source != null);
            if (i.Source == "")
            {
                Require(!i.Visible || !i.Definition.File);
                continue;
            }
            Require(i.Definition.File && i.Source == Path.GetFileName(i.Source) &&
                !i.Source.Contains(':') && Path.GetExtension(i.Source).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp");
            i.Source = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, i.Source);
            Require((File.GetAttributes(i.Source) & FileAttributes.ReparsePoint) == 0);
            _ = Decode(i.Source, 64);
        }
        return p;
    }

    public static Preset Recover(string path)
    {
        try { return Read(path); }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or ArgumentException or NotSupportedException)
        {
            using var doc = File.Exists(path) ? TryParse(path) : null;
            if (doc?.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("Version", out var v)
                && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int version) && version > 4) throw;
            var last = Read(path + ".bak");
            if (File.Exists(path)) File.Move(path, path + ".damaged-" + Guid.NewGuid().ToString("N"));
            last.Save(path);
            return last;
        }
    }

    static JsonDocument? TryParse(string path)
    {
        if (new FileInfo(path).Length > 128 * 1024) return null;
        try { return JsonDocument.Parse(File.ReadAllBytes(path)); }
        catch (JsonException) { return null; }
    }

    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        var copy = Copy() with { Version=Styles.Count>0 || Items.Any(i=>i.Kind is "Text" or "Shape" or "Dial" || i.Group!="" || i.Angle!=0)
            ? 4 : Items.Any(i=>i.Kind is "Music" or "Visualizer")?3:2 };
        foreach (var i in copy.Items.Where(x => x.Source != ""))
        {
            using var input = File.OpenRead(i.Source);
            var name = Convert.ToHexString(SHA256.HashData(input)) + Path.GetExtension(i.Source).ToLowerInvariant();
            var dest = Path.Combine(dir, name);
            if (!File.Exists(dest))
            {
                var temp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try { File.Copy(i.Source, temp); File.Move(temp, dest); }
                finally { File.Delete(temp); }
            }
            else if (!string.Equals(dest, i.Source, StringComparison.OrdinalIgnoreCase))
            {
                using var other = File.OpenRead(dest);
                if (Convert.ToHexString(SHA256.HashData(other)) != Path.GetFileNameWithoutExtension(name))
                    throw new IOException("An asset with a conflicting name already exists.");
            }
            i.Source = name;
        }
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(copy, new JsonSerializerOptions { WriteIndented = true }));
            _ = Read(tmp);
            if (File.Exists(path))
            {
                using var existing=TryParse(path);
                if (existing?.RootElement.ValueKind == JsonValueKind.Object &&
                    existing.RootElement.TryGetProperty("Version", out var version) &&
                    version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out int number) && number > 4)
                    throw new InvalidDataException("A newer version of Reverie owns this scene. Export to a different file.");
                File.Replace(tmp, path, path + ".bak");
            }
            else
            {
                File.Move(tmp, path);
                if (!File.Exists(path+".bak")) File.Copy(path,path+".bak");
            }
        }
        finally { File.Delete(tmp); }
    }

    public static BitmapSource Decode(string file, int maxSide = 2048)
    {
        using var stream = File.OpenRead(file);
        return Decode(stream,maxSide);
    }
    public static BitmapSource Decode(Stream stream,int maxSide)
    {
        Require(stream.Length is > 0 and <= 33554432);
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        Require((long)frame.PixelWidth * frame.PixelHeight <= 50000000 && Math.Max(frame.PixelWidth, frame.PixelHeight) <= 16000);
        var width = frame.PixelWidth;
        var height = frame.PixelHeight;
        // Keep a decoded 32-bit frame around 32 MiB or less, including square crops.
        maxSide=Math.Min(maxSide,(int)(Math.Max(width,height)*Math.Sqrt(8388608d/width/height)));
        stream.Position = 0;
        var result = new BitmapImage();
        result.BeginInit();
        result.CacheOption = BitmapCacheOption.OnLoad;
        result.StreamSource = stream;
        if (width >= height) result.DecodePixelWidth = Math.Min(maxSide, width);
        else result.DecodePixelHeight = Math.Min(maxSide, height);
        result.EndInit();
        result.Freeze();
        return result;
    }

    public static string Sample(BitmapSource image)
    {
        var small = new TransformedBitmap(image, new ScaleTransform(64d / image.PixelWidth, 64d / image.PixelHeight));
        var pixels = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
        var data = new byte[pixels.PixelWidth * pixels.PixelHeight * 4];
        pixels.CopyPixels(data, pixels.PixelWidth * 4, 0);
        var bins = new Dictionary<int, (int score, int r, int g, int b, int n)>();
        for (int k = 0; k < data.Length; k += 4)
        {
            if (data[k + 3] < 160) continue;
            int r = data[k + 2], g = data[k + 1], b = data[k];
            int chroma = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            int key = (r >> 5) * 64 + (g >> 5) * 8 + (b >> 5);
            var v = bins.GetValueOrDefault(key);
            bins[key] = (v.score + chroma + 4, v.r + r, v.g + g, v.b + b, v.n + 1);
        }
        if (bins.Count == 0) throw new InvalidDataException("No visible colors in this image.");
        var best = bins.Values.MaxBy(v => v.score);
        int tone(int c) => (int)(c / (double)best.n * .75 + 63);
        return $"#{tone(best.r):X2}{tone(best.g):X2}{tone(best.b):X2}";
    }


}

sealed class Focus
{
    public int Minutes { get; private set; } = 25;
    public int Seconds { get; private set; } = 1500;
    DateTimeOffset? end;
    public bool Running => end != null;
    public void Reset(int? minutes = null) { Minutes = minutes ?? Minutes; Seconds = Minutes * 60; end = null; }
    public bool Update(DateTimeOffset now)
    {
        if (end == null) return false;
        Seconds = (int)Math.Clamp(Math.Ceiling((end.Value - now).TotalSeconds), 0, Minutes * 60);
        if (Seconds > 0) return false;
        end = null;
        return true;
    }
    public void Toggle(DateTimeOffset now)
    {
        if (Running) { Update(now); end = null; return; }
        if (Seconds == 0) Reset();
        end = now.AddSeconds(Seconds);
    }
}
