namespace Scrimshot.Linux;

/// <summary>Komut satırı seçenekleri.</summary>
public sealed record CommandLineOptions
{
    public const string HelpText = """
        Scrimshot — ekran görüntüsü aracı

        Kullanım: scrimshot [seçenekler]

          (seçeneksiz)            Tepside çalışır; zaten çalışıyorsa yakalamayı başlatır.
          -c, --capture           Hemen ekran görüntüsü al (masaüstü kısayoluna atamak için).
          -s, --settings          Ayarlar penceresini aç.
              --quit              Çalışan Scrimshot'u kapat.
              --autostart         Oturum açılışında başlatıldı (bildirim göstermez).
              --image DOSYA       Ekran yerine bu görüntüyü kullan (geliştirme ve test).
              --selftest-capture DOSYA
                                  Arayüz açmadan ekran görüntüsü alıp PNG olarak yaz ve çık.
          -v, --verbose           Günlüğü standart hata akışına da yaz.
              --version           Sürümü yaz.
          -h, --help              Bu yardımı göster.

        Wayland'de genel kısayol için masaüstü ayarlarından bir tuşa  scrimshot --capture  komutunu atayın.
        """;

    /// <summary>Çalışan örneğe iletilecek komut: "open", "capture", "settings" veya "quit".</summary>
    public string Command { get; init; } = "open";

    public bool Autostart { get; init; }

    public bool Verbose { get; init; }

    public bool ShowHelp { get; init; }

    public bool ShowVersion { get; init; }

    public string? ImagePath { get; init; }

    public string? SelfTestOutput { get; init; }

    public string? Error { get; init; }

    public static CommandLineOptions Parse(IReadOnlyList<string> args)
    {
        var o = new CommandLineOptions();
        for (var i = 0; i < args.Count; i++)
        {
            var a = args[i];
            string? Next() => i + 1 < args.Count ? args[++i] : null;
            o = a switch
            {
                "-c" or "--capture" => o with { Command = "capture" },
                "-s" or "--settings" => o with { Command = "settings" },
                "--quit" => o with { Command = "quit" },
                "--autostart" => o with { Autostart = true },
                "-v" or "--verbose" => o with { Verbose = true },
                "-h" or "--help" => o with { ShowHelp = true },
                "--version" => o with { ShowVersion = true },
                "--image" => Next() is { } img ? o with { ImagePath = img } : o with { Error = "--image bir dosya yolu ister." },
                "--selftest-capture" => Next() is { } file ? o with { SelfTestOutput = file } : o with { Error = "--selftest-capture bir dosya yolu ister." },
                _ => o with { Error = $"Bilinmeyen seçenek: {a}" },
            };
        }

        return o;
    }
}
