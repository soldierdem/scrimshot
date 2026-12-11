using System.Text;

namespace Scrimshot.Services;

/// <summary>Kayıt dosyası adını şablondan üretir. Belirteçler: {date} {time} {width} {height} {counter}.</summary>
public static class FileNameTemplate
{
    // Her iki platformda da geçersiz sayılacak karakterler (dosyalar Windows'a taşınabilir).
    private static readonly char[] Invalid = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    public static string Build(string template, int width, int height, DateTime now, string? directory = null, string extension = ".png")
    {
        var name = template
            .Replace("{date}", now.ToString("yyyy-MM-dd"), StringComparison.OrdinalIgnoreCase)
            .Replace("{time}", now.ToString("HH-mm-ss"), StringComparison.OrdinalIgnoreCase)
            .Replace("{width}", width.ToString(), StringComparison.OrdinalIgnoreCase)
            .Replace("{height}", height.ToString(), StringComparison.OrdinalIgnoreCase);

        if (name.Contains("{counter}", StringComparison.OrdinalIgnoreCase))
        {
            var counter = 1;
            string candidate;
            do
            {
                candidate = name.Replace("{counter}", counter.ToString("000"), StringComparison.OrdinalIgnoreCase);
                counter++;
            }
            while (directory is not null && File.Exists(Path.Combine(directory, Sanitize(candidate) + extension)) && counter < 100000);

            name = candidate;
        }

        name = Sanitize(name);
        return string.IsNullOrWhiteSpace(name) ? "Scrimshot" : name;
    }

    public static string Sanitize(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            sb.Append(char.IsControl(c) || Array.IndexOf(Invalid, c) >= 0 ? '_' : c);
        }

        return sb.ToString().Trim().TrimEnd('.');
    }
}
