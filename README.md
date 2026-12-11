<p align="center">
  <img src="src/Scrimshot.Linux/Assets/icons/scrimshot-128.png" width="96" alt="Scrimshot">
</p>

<h1 align="center">Scrimshot</h1>

<p align="center">
  Hızlı, sade ve açık kaynak ekran görüntüsü aracı — Windows ve Linux.<br>
  <sub>Fast, minimal, open-source screenshot tool for Windows and Linux: select, annotate, copy, save, pin, OCR, search.</sub>
</p>

<p align="center">
  <a href="https://github.com/soldierdem/scrimshot/releases/latest"><b>İndir</b></a> ·
  <a href="#kurulum">Kurulum</a> ·
  <a href="#kısayollar">Kısayollar</a> ·
  <a href="#gizlilik">Gizlilik</a> ·
  <a href="#derleme">Derleme</a>
</p>

---

Kısayola basın, ekran donar; bir alan sürükleyin, üstüne çizin, `Ctrl+C` ile panoya alın. Hepsi bu kadar.

- **Seçim:** tüm monitörlerde dondurulmuş ekran, sürükle / taşı / 8 yönden boyutlandır, canlı `1280 × 720` etiketi
- **İşaretleme:** dikdörtgen, ok, çizgi, kalem, fosforlu kalem, metin, adım numarası, bulanıklaştır, pikselleştir · 8 renk, 3 kalınlık · geri al / yinele · tam çözünürlükte dışa aktarım
- **Eylemler:** panoya kopyala, PNG/JPG kaydet, ekrana sabitle (her zaman üstte, yakınlaştır, saydamlaştır)
- **Metin tanıma (OCR):** seçimdeki metni panoya kopyala — Türkçe ve İngilizce, tamamen cihazda
- **Web araması:** seçimi tek tıkla **Google Lens**'te ara · seçimdeki metni Google / Bing / DuckDuckGo / Yandex'te ara
- **Renk seçici:** piksel ızgaralı büyüteç, HEX veya RGB kopyalar
- **Hafif:** boşta ~7 MB çalışma kümesi (Windows), tek örnek, odak çalmayan bildirimler

## İndirme

[Son sürüm](https://github.com/soldierdem/scrimshot/releases/latest) sayfasında:

| Dosya | Platform | Not |
|---|---|---|
| `Scrimshot-<sürüm>-setup.exe` | Windows 10/11 x64 | Önerilen. Yönetici izni istemez; .NET 8 Masaüstü Çalışma Zamanı yoksa indirip kurmayı önerir. |
| `Scrimshot-<sürüm>-portable.exe` | Windows 10/11 x64 | Tek dosya, kurulumsuz. [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) gerekir. |
| `scrimshot_<sürüm>_amd64.deb` | Ubuntu / Debian / Mint / Pop!_OS | .NET gömülüdür, ayrıca kurulum gerekmez. |
| `scrimshot-<sürüm>-linux-x64.tar.gz` | Diğer Linux dağıtımları | Klasörü açıp `./scrimshot` çalıştırın. |

`SHA256SUMS.txt` ile indirdiğiniz dosyayı doğrulayabilirsiniz.

## Kurulum

### Windows

`Scrimshot-<sürüm>-setup.exe` dosyasını çalıştırın. Scrimshot tepside çalışır; `PrintScreen` veya
`Ctrl+Alt+Shift+S` ile yakalama başlar. Daha önce **SnapForge** adıyla kullandıysanız ayarlarınız ve geçmişiniz
ilk açılışta otomatik taşınır.

> Windows 11'de `PrintScreen` varsayılan olarak Ekran Alıntısı Aracı'na bağlıdır. Scrimshot'un kullanabilmesi için
> *Ayarlar › Erişilebilirlik › Klavye › "Ekran alıntısı aracını açmak için Print Screen tuşunu kullan"* seçeneğini
> kapatın (veya alternatif kısayolu kullanın).

### Linux (Debian / Ubuntu)

```bash
sudo apt install ./scrimshot_0.1.0_amd64.deb
```

`apt` önerilen paketleri de kurar: metin tanıma için `tesseract-ocr` + `tesseract-ocr-tur`, pano için `xclip` /
`wl-clipboard`, bildirimler için `libnotify-bin`. Ardından uygulama menüsünden **Scrimshot**'u açın.

| | X11 | Wayland (GNOME, KDE…) |
|---|---|---|
| Ekran görüntüsü | XGetImage (anında) | xdg-desktop-portal (GNOME ilk seferde izin sorar) |
| Genel kısayol | Ayarlar'dan (`PrintScreen` masaüstünce tutuluyorsa başka bir tuş seçin) | Masaüstü ayarlarından bir tuşa `scrimshot --capture` atayın |
| Pano | xclip | wl-clipboard |
| Tepsi simgesi | Var | GNOME'da *AppIndicator* eklentisi gerekir (Ubuntu'da hazır gelir) |

**Wayland kısayolu (GNOME):** *Ayarlar › Klavye › Klavye Kısayolları › Özel Kısayollar › +* → Komut:
`scrimshot --capture`. KDE'de: *Sistem Ayarları › Kısayollar › Yeni › Komut*.

Komut satırı: `scrimshot --help`

## Kısayollar

**Genel:** `PrintScreen` (ana), `Ctrl+Alt+Shift+S` (alternatif) — Ayarlar'dan değiştirilebilir.

**Yakalama ekranında:**

| Tuş | Eylem |
|---|---|
| Sürükle | Alan seç · içinden sürükle: taşı · kenar/köşe: boyutlandır |
| `Ctrl+C` / `Enter` / çift tık | Panoya kopyala ve kapat |
| `Ctrl+S` | Kaydet |
| `Ctrl+P` | Ekrana sabitle |
| `Ctrl+T` | Metni kopyala (OCR) |
| `Ctrl+G` | Görseli Google Lens'te ara |
| `Ctrl+Shift+G` | Metni web'de ara (motor Ayarlar'dan seçilir) |
| `Ctrl+Z` / `Ctrl+Y` | Geri al / Yinele |
| `Ctrl+A` | Monitörün tamamını seç |
| Ok tuşları | Seçimi 1 px taşı (`Shift`: 10 px, `Ctrl`: boyutlandır) |
| `V R A L P H T N B X` | Seç, Dikdörtgen, Ok, Çizgi, Kalem, Fosforlu, Metin, Adım, Bulanık, Piksel |
| `I` | Renk seçici (tık: HEX, `Shift`+tık: RGB) |
| `Shift` (çizerken) | 45° adım / kare |
| Sağ tık | Seçimi kaldır · seçim yoksa çık |
| `Esc` | İptal |

**Sabitlenmiş görüntüde:** sürükle (taşı), tekerlek (yakınlaştır), `Ctrl+Tekerlek` (saydamlık), `Ctrl+C`, `Ctrl+S`,
`Ctrl+G`, çift tık / `Esc` (kapat), sağ tık (menü).

## Gizlilik

Scrimshot hiçbir şeyi kendiliğinden internete göndermez, telemetri yoktur. Tek istisna, sizin **Görseli ara**
(`Ctrl+G`) dediğiniz an: seçili görüntü PNG olarak (en uzun kenar en fazla 2000 px) yalnızca `lens.google.com`'a
yüklenir ve sonuç varsayılan tarayıcıda açılır. **Metni ara** seçeneğinde OCR cihazda çalışır; dışarıya yalnızca
okunan metin, arama adresinin içinde gider.

## Platform farkları

| | Windows | Linux |
|---|---|---|
| Arayüz | WPF | Avalonia |
| OCR | `Windows.Media.Ocr` (Windows dil paketi) | Tesseract |
| Geçmiş galerisi | Var | Henüz yok |
| Karışık DPI'lı çoklu monitör | Tek pencere, piksel hassas | Monitör başına bir pencere |

## Derleme

Gereksinimler: .NET 8 SDK. Windows uygulaması yalnızca Windows'ta derlenir; Linux uygulaması her iki sistemde de
derlenir (Windows'ta `--image` ile bir görüntü üzerinde denenebilir).

```bash
# Windows
dotnet build Scrimshot.sln
dotnet test Scrimshot.sln
dotnet run --project src/Scrimshot.Windows

# Linux
dotnet test tests/Scrimshot.Linux.Tests        # başsız Avalonia arayüz testleri dahil
dotnet run --project src/Scrimshot.Linux
```

Paketler (`artifacts/release/` altına):

```powershell
pwsh -File build/package-windows.ps1   # setup.exe (Inno Setup 6) + portable.exe
pwsh -File build/package-linux.ps1     # .deb + .tar.gz (dpkg gerektirmez, Windows'ta da çalışır)
```

Canlı Google Lens testi: `SCRIMSHOT_NETWORK_TESTS=1 dotnet test`.

## Mimari

```
src/Scrimshot.Shared    Platformdan bağımsız çekirdek: ayarlar, modeller, web araması, dosya adı şablonu,
                        bulanıklaştırma/pikselleştirme (PixelOps), ikon yolları, günlük
src/Scrimshot.Windows   WPF uygulaması: Win32 yakalama (GDI), RegisterHotKey, Shell_NotifyIcon, Windows OCR,
                        geçmiş galerisi, Per-Monitor V2 DPI
src/Scrimshot.Linux     Avalonia uygulaması: X11 XGetImage / Wayland portal, XCB genel kısayollar, Tesseract,
                        wl-copy / xclip, notify-send, Unix soketiyle tek örnek
tests/                  xUnit: seçim ve görüntü işleme, kısayol ayrıştırma, OCR, web araması, sızıntı testi,
                        başsız Avalonia ile yakalama ekranı etkileşimleri
build/                  Yayın ve paketleme betikleri, Inno Setup betiği
```

**Veri konumları** — Windows: `%APPDATA%\Scrimshot\settings.json`, `%LOCALAPPDATA%\Scrimshot\`. Linux:
`~/.config/scrimshot/settings.json`, günlük `~/.local/state/scrimshot/scrimshot.log`.

## Lisans

[MIT](LICENSE)
