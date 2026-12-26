$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$rows=foreach($name in 'ProfileCall','ProfileVideo','More','Microphone','RecordVideo','AttachClip','ChatEdit'){
 $im=[Drawing.Bitmap]::new((Resolve-Path "Assets/TelegramIos/$name.png").Path)
 $out=[IO.MemoryStream]::new()
 $def=[IO.Compression.DeflateStream]::new($out,[IO.Compression.CompressionMode]::Compress,$true)
 for($y=0;$y -lt $im.Height;$y++){for($x=0;$x -lt $im.Width;$x++){$def.WriteByte($im.GetPixel($x,$y).A)}}
 $def.Dispose()
 '                case "'+$name+'": return Decode('+$im.Width+', '+$im.Height+', "'+[Convert]::ToBase64String($out.ToArray())+'", color);'
 $im.Dispose()
 $out.Dispose()
}
$src=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace Khoilegram.Controls
{
    // Original TelegramIos alpha masks, packed by Pack-ChatIcons.ps1.
    // Avoid per-chat file opens and PNG decoding. Keep the per-view cache bounded.
    public sealed class ChatIcon : Grid
    {
        [ThreadStatic] private static Dictionary<(string, Color), WriteableBitmap> _cache;
        private readonly Image _image = new Image { Stretch = Stretch.Uniform };

        public ChatIcon()
        {
            IsHitTestVisible = false;
            Children.Add(_image);
        }

        public static readonly DependencyProperty AssetProperty = DependencyProperty.Register(
            nameof(Asset), typeof(string), typeof(ChatIcon), new PropertyMetadata(null, Changed));
        public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
            nameof(Foreground), typeof(Brush), typeof(ChatIcon), new PropertyMetadata(null, Changed));

        public string Asset { get => (string)GetValue(AssetProperty); set => SetValue(AssetProperty, value); }
        public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

        private static void Changed(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var icon = (ChatIcon)sender;
            var asset = icon.Asset;
            if (string.IsNullOrEmpty(asset) || !(icon.Foreground is SolidColorBrush brush)) return;
            var color = brush.Color;
            if (_cache == null) _cache = new Dictionary<(string, Color), WriteableBitmap>();
            if (!_cache.TryGetValue((asset, color), out var bitmap))
            {
                bitmap = LoadMask(asset, color);
                if (_cache.Count >= 20) _cache.Clear();
                _cache[(asset, color)] = bitmap;
            }
            icon._image.Source = bitmap;
        }

        private static WriteableBitmap LoadMask(string asset, Color color)
        {
            switch (asset)
            {
MASKS
                default: return null;
            }
        }

        private static WriteableBitmap Decode(int width, int height, string encoded, Color color)
        {
            var bytes = new byte[width * height * 4];
            using (var input = new MemoryStream(Convert.FromBase64String(encoded)))
            using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
            {
                int offset = 0, count;
                while (offset < width * height && (count = deflate.Read(bytes, offset, width * height - offset)) > 0)
                    offset += count;
            }
            for (int i = width * height - 1; i >= 0; i--)
            {
                int alpha = bytes[i] * color.A / 255;
                bytes[4 * i] = (byte)(color.B * alpha / 255);
                bytes[4 * i + 1] = (byte)(color.G * alpha / 255);
                bytes[4 * i + 2] = (byte)(color.R * alpha / 255);
                bytes[4 * i + 3] = (byte)alpha;
            }
            var bitmap = new WriteableBitmap(width, height);
            using (var pixels = bitmap.PixelBuffer.AsStream()) pixels.Write(bytes, 0, bytes.Length);
            bitmap.Invalidate();
            return bitmap;
        }
    }
}
'@
$src.Replace('MASKS',($rows -join [Environment]::NewLine)) | Set-Content Controls/ChatIcon.cs -Encoding UTF8
