using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using Scrimshot.Core;

namespace Scrimshot.Services;

/// <summary>
/// Panoya görüntü/metin yazar. Görüntüler hem CF_DIB (24 bit) hem "PNG" biçiminde konur;
/// böylece Paint, Office, tarayıcılar ve sohbet uygulamaları sorunsuz yapıştırır.
/// Pano başka bir işlem tarafından kilitliyse birkaç kez yeniden dener.
/// </summary>
public static class ClipboardService
{
    private const int Attempts = 10;

    public static bool SetImage(BitmapSource image)
    {
        using var dib = BitmapHelper.CreateDibStream(image);
        using var png = new MemoryStream(BitmapHelper.EncodePng(image));
        var data = new DataObject();
        data.SetData(DataFormats.Dib, dib, false);
        data.SetData("PNG", png, false);
        return SetData(data);
    }

    public static bool SetText(string text)
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text, false);
        data.SetData(DataFormats.Text, text, false);
        return SetData(data);
    }

    private static bool SetData(DataObject data)
    {
        for (var i = 0; i < Attempts; i++)
        {
            try
            {
                // copy: true → OleFlushClipboard; veriler uygulama kapansa da panoda kalır.
                Clipboard.SetDataObject(data, copy: true);
                return true;
            }
            catch (Exception ex) when (ex is COMException or ExternalException)
            {
                if (i == Attempts - 1)
                {
                    Log.Error("Panoya yazılamadı", ex);
                    return false;
                }

                Thread.Sleep(40);
            }
        }

        return false;
    }
}
