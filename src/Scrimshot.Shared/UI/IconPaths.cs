namespace Scrimshot;

/// <summary>24×24 tuval için kontur tabanlı ikon yolları (SVG path sözdizimi); her iki arayüz de kullanır.</summary>
public static class IconPaths
{
    public const string Select = "M6,3 L6,19 L10,15 L13,21.5 L15.5,20.5 L12.5,14 L18,14 Z";
    public const string Arrow = "M5,19 L18,6 M10,6 L18,6 L18,14";
    public const string Rectangle = "M4,6 L20,6 L20,18 L4,18 Z";
    public const string Line = "M5,19 L19,5";
    public const string Pen = "M4,18 C6,10 9,8 11,13 C13,18 16,15 17,10 C17.6,7.5 19,6 20,6";
    public const string Highlighter = "M14,4 L20,10 L11,19 L6,19 L5,18 L5,13 Z M3,21 L13,21";
    public const string Text = "M5,6 L5,4 L19,4 L19,6 M12,4 L12,20 M9,20 L15,20";
    public const string Blur = "M12,3 C12,3 6,10 6,14.5 A6,6 0 0 0 18,14.5 C18,10 12,3 12,3 Z M9.5,15 A2.5,2.5 0 0 0 12,17.5";
    public const string Pixelate = "M4,4 L20,4 L20,20 L4,20 Z M4,9.33 L20,9.33 M4,14.67 L20,14.67 M9.33,4 L9.33,20 M14.67,4 L14.67,20";
    public const string Step = "M12,3 A9,9 0 1 1 11.99,3 Z M10.5,8.5 L12.5,7.5 L12.5,16.5 M10.5,16.5 L14.5,16.5";
    public const string Undo = "M9,5 L4,10 L9,15 M4,10 L14,10 A6,6 0 0 1 14,22 L11,22";
    public const string Redo = "M15,5 L20,10 L15,15 M20,10 L10,10 A6,6 0 0 0 10,22 L13,22";
    public const string Copy = "M8,8 L20,8 L20,20 L8,20 Z M4,16 L4,4 L16,4";
    public const string Save = "M12,3 L12,15 M7,10 L12,15 L17,10 M4,19 L20,19";
    public const string Pin = "M14,3 L21,10 M15.5,4.5 L11,9 L6,9.5 L14.5,18 L15,13 L19.5,8.5 M10,14 L4,20";
    public const string Ocr = "M4,8 L4,4 L8,4 M16,4 L20,4 L20,8 M20,16 L20,20 L16,20 M8,20 L4,20 L4,16 M8,9 L16,9 M12,9 L12,16";
    public const string Picker = "M19.5,4.5 A2.5,2.5 0 0 0 16,4.5 L13.5,7 L12.5,6 L11,7.5 L16.5,13 L18,11.5 L17,10.5 L19.5,8 A2.5,2.5 0 0 0 19.5,4.5 Z M12,8.5 L4.5,16 L4,20 L8,19.5 L15.5,12";
    public const string Close = "M6,6 L18,18 M18,6 L6,18";
    public const string Camera = "M4,8 L7,8 L9,5 L15,5 L17,8 L20,8 L20,19 L4,19 Z M12,10 A3.5,3.5 0 1 1 11.99,10 Z";
    public const string History = "M4,12 A8,8 0 1 0 6.3,6.3 M4,4 L4,8 L8,8 M12,8 L12,12 L15,14";
    public const string Settings = "M12,9 A3,3 0 1 1 11.99,9 Z M12,2.5 L13.5,5 L16.5,4.5 L17,7.5 L19.5,9 L18,12 L19.5,15 L17,16.5 L16.5,19.5 L13.5,19 L12,21.5 L10.5,19 L7.5,19.5 L7,16.5 L4.5,15 L6,12 L4.5,9 L7,7.5 L7.5,4.5 L10.5,5 Z";
    public const string Exit = "M12,3 L12,11 M7,6 A7,7 0 1 0 17,6";
    public const string Folder = "M3,6 L9,6 L11,8 L21,8 L21,19 L3,19 Z";
    public const string Delete = "M4,7 L20,7 M9,7 L9,4 L15,4 L15,7 M6,7 L7,20 L17,20 L18,7 M10,11 L10,16 M14,11 L14,16";
    public const string ZoomReset = "M10.5,4 A6.5,6.5 0 1 1 10.49,4 Z M15.5,15.5 L20,20 M8,10.5 L13,10.5";
    public const string Opacity = "M12,3 A9,9 0 1 1 11.99,3 Z M12,3 L12,21";
    public const string Check = "M5,12.5 L10,17 L19,7";
    public const string Info = "M12,11 L12,17 M12,7 L12,7.5";
    public const string Warning = "M12,8 L12,13 M12,16.5 L12,17";
    public const string Search = "M10.5,4 A6.5,6.5 0 1 1 10.49,4 Z M15.3,15.3 L20,20";
    public const string ImageSearch = "M3,7 L3,4 L6,4 M14,4 L17,4 L17,7 M3,13 L3,16 L6,16 M10.5,8 A3.5,3.5 0 1 1 10.49,8 Z M13,14 L20,21";
    public const string TextSearch = "M4,5 L14,5 M9,5 L9,15 M15,11 A3.5,3.5 0 1 1 14.99,11 Z M17.5,17 L21,20.5";
}
