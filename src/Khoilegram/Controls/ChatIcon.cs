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
                case "ProfileCall": return Decode(64, 64, "pddNSFRRFAfwW5ONY6WCUUYEUYSlLkKJEl1IBJML6WNWEmQtKhF0UdBAbpSgVkK0KD+XUQZli7SUCIqCgkCDwpQUyjDUUWdEaqxxTs+HTPe8d968c2b+y3vf78+dN3fe3KeUmcyLfWGY7CpSqaX6O5iJnk+JX4/DWmKVKfBb8D9jXjEPgp5mKa+IIR/dJ+OeL4DzQuYvgTVnRH7U5qdzBbzcxgHaBL6F8CtH+P454WHYw/ZfKQ/1bL9A+m/ruZ7kAIfT9LVcH6Z9HdcP0569B5/Qfj/XXyP5Zy5XVektX3mjBH/M5uQGnsgR+LM2vlwi4Cr7l9XzN7+ZbgvvkXF1EPPRLUKvBpEvl3JVgfxWsVd9ur8g98Urmv+xSV7QoS+gQ+7zQnqB7P/DzDndh1M4RfTrBWPy72An+gRvM8QFAbQJHrGf34ngn0Gn2Hs/ooK766QFu0JprsCPDzJdG2xLrGq8ednvfMCqRx6e+tDsxuCsOTwfzHQqaMUF77ZpcwWfEuPjx50K7uGC8dLETCCiTzzcQfsM/CyB32vnWU9rHE9EGugd4nuDr4MHecbo9tdgy4dSsmDzK8t1M1cKTv+0c+OUdDubXIG1wDlTAbJggF0AV8mbeJ/t48fIm3CDXTBIelX3h+kXaK+Ohtztav46eLV7iOVHnLzKauf4ZA/7U3Pu/lASr/J73fhAMm6kZiopX9zj4lXunZgzj1W7cSMHyDcEk9cwuJGyZ3GKR07w+Ooa2uzH7Jd72dxIVm3/sq7fn5RoMz5/U8/QzBLMjvQ2FiZG/wE=", color);
                case "ProfileVideo": return Decode(96, 62, "7ZhNTBNREMfn7S4tSqQNpVpFLUaIFQgeqlFJFLTGg1GvyNV4bvArPXj1ZsSDmHglXtCzMd7QeDCaiApiaExM/EggfgQhGtMu+4a3ywLbdtfudncSD8yhafa9/c3sm9md9/4AhjFZ/NRHmxOtHfsP/sPSqWSiORISk2UG7k3Q4z1XRie/Y3XjM+Mj2XQUQHKNVyDc/9S4Watu3Jj48BQTt7mzOkjdQ1RVjXMX8SPXFlUV8U7SpQMZjk+iuugGvWZi/stu5yVisiJLK/iTs1h0FXnJUxQw3+nkwJJ7GfZ9wKJXum5FfJ0AhyradfH20LkNYpRBw/3a8GKNcNgufuHy2rwm/L/vBUliA6h6XhzTOB6pxEsQumWO/z4KEHuOHlNr5Y/ZVMvGu/qIMA3HG6GvdryOaK+IftMImu+IcNAnXddUH3x+tbSEJIg8WFtvrl1qeCy8+LDREj6DpkeWauGYi05jrdk1AFNWPoP4GKrW4Vz8jw+8AMxa+AxaXpRkU/CTvpaH44+m1VdMhrY3pTTB7/LJ/7nd5IsO0v2uDCb4PT75c7tNvgKH8+WlLvjHfPJ/dSzzFTjxEcsrXfAzPvnzaSPBCpz5XIHX+acD4Usw8K0Sr/PPBsFnMLhgxwmIL8P5gi0mGL7C2r/YU4Lhh+GmwzcmoPjrnjh844PhQ+sELb8z7wBZ56/z/wN+FzG/bYr0/ZJDz0j5YbiB9iefgOJnOz/ZP0Bg/eUCZX/R+2PWqT9S93fq/Qn1/op6f0i9v6Xen1OfL6jPR9TnO+Lz6WXi83WGVh94G6HVN3qJ9JncnCiawnRG/KfRl1qyw0P99cYooT7GzIyQ6nvk+qRVX+XV9dVlJ1701VV9eGLGRaL/fn3lVR9e0bcjsS3bkntTuh0oE7YPpfcY13ds3Rxr9KBvLwE=", color);
                case "More": return Decode(92, 92, "tZprSBRRFMeP2bZrpbv0JCxjM3FFizKi1qKHuUSJj7IvgVISPUgri2zJ6IMYJEQP7E1YQRGFH0oRi6IiiwqiEutDGFrWtl/6ovYyTbfZc2dn7q6zu7M7c86Xnfnfc39zd+c+zr1nAVSZaUFBSeWR2tqa/cX588eoq6PCJhQebv4y7OFsqLupKs+iGZxa+WTAo2j9j/fP0tLiitfKXNGGX5ZF2frkC30hyWi9dUmRk21Xh8KTvTZYnxwZ2Xx20O/Ld90+vnOt3Wa1pmXllp9s/OxH/1s3PgJ08Xeu6sfTuRMDHabkn//Eubg3qiVPuiPX6qyeHczNVsM1v2HE4xVtqUuq8Sg3JpRnTH6r5Nq9SAX6gPRL384M773wrs97oCKcr6nB59u+TEVDBFv+3lfjlimkY8JT0e+306AODWA4+Ees1JoQwm38S9HrbZpastfS2sRqL8YF9Yl7LPqciHCmM57yvfy4IB4G8b0MlEZG9toWsQc0jlIuv86K+7IjRwM4frDa5xRLnSJ6cTRoALsIr1QoW/EPi3oWRocW4L8Q8G/5iJIpblayJlo0QB6bOd2TAwua2DfaHj0aYAdj3AmQi5hcrwUNcIVRCv3EhG8ovtG4ghvZIHLF8yLr+z9TtaGFpfs3G3uclMLW8rAzWXjbx0YfFwFcY5NIrHZ27DtEXZaEFNZ5VmpHA2QjalBq+CW8b9EDDXAPYefFOwuO1uF5+rAz2cxhZndleHdfHzQAm6i3sRu2IOTpxS5A3HO8noExaodeaIjpxJ840Xtdgc+p1o0NNQjc4718hpcRLZChLR2BT4QrM47JD/qhATq8xL/CpLIan1KnJ/sMInMADuPFOj3ZGxBZBdCMb3XEWqHFpiK7EQDXsm490QAYrbrAjL27ObA0zjpBoY5x5lQF1TB9WkC4i4HOUPwcbP8x/7KlLULnad8aMOfOvSnM/F3OgIgy6WKvsP7W+sXfxxGazrpJuZ/7IXGr89AvdizpZ+qbRF7N6WHq13RO3I2SoxQ/Cnj3TR6fNXCqXYrL20bLqlXay301y+o6VDazR2RxEINbYnu4GPyVrJbI6g1ZPSSrbIHYVYUfGRzbIbtz0Z2VUx9I6th+Wf0sI5ag4DyKH/yGaS9HaZXUIo8SxcapHvklZ+jBTg3JpvxNKN8lZR+kHDuUYz7YXGVR2isaLUpnMQaLRXmuopxjSdcGyjWNci2mjCEoYx/SmI0y1qSMkUlje8o9CeVeinQPSLl3Jd1zU54VkJ5xUJ7NkJ4pkZ6FUZ7hkZ49kp6Zkp71Up5Rk56tk+YESHMZQJmDgYDcUbDXjjYq0tyRf87LFSrnxW1eVOa8gDJXB8o5xvWr7JmZWauKNOYYgTI36jW6nK7X6HLRaGQ5dLH1VLl/n5kWOErKDgi2szhH9X8W/gM=", color);
                case "Microphone": return Decode(56, 75, "7ZdLaxpRFMdHIcTUx0CyC8RABFdZJdRFalZZZW0gVNpNS+zCtisfKLYmoKTQKfkGljYN9VGFrAMR+vgAWeThwkCVSMymTZQkSHTac+6d0XEe6q5Qz+LOPf9zf3fmnhnuPcMwSqZ3cvlCrVbIv3XqFQcomiFQ5UWrBgx9YitlXmIlVz+ULs7LLKbrjaXkGM8ne4L0bo20224y2d3pBvHjvdZGhmVtgmDLEUV7jQZMSdPXqfmbmBzNrAZxbp9U9KMY0MD0F/iQ3TI+alXjA1jElMx0yzZMjlOd4yCekutp0Dl1Lg/xh3LdDXpenStA3C7X7aAX1LkaxE1y3QR6TZ3DhA8UGHJDbsj9DxzrWWMH41iPh2XYU54vsoNwbBGIZ6CsUamv/cwDjicMrbAV97V/vgMn9Bzaz1TKg+OWc5L9OgmO9zG0X6mE50NazqU6H+obOI8WoC1SyQlOw9aNzeB5tEi9U3AWxnGohUh6rFty3VwW1At6/llwknGmBBfhDApgwv1SzIdisHOtPxnmPVwzVDTgLE0J6MPzvSyc71/AS1C+PkZVF87N59r1RJYoK9Qfq9PnM2PniTCuV/3yFG8D38ZH6J3do7ouyStYSqiXjGfgfoDuXAu6UWFCpfosLpZZUXBbc9jfxltPiolwlaRUeUUMTeKitoljvQHn+6gYVa0/R3+AcmOl7hu+YxY0sd7lJPXuJxy4KbhsBf0I08Ne4bCKRRQc17jcDc0qU7eBCby+36GtosTvmtUx8y4Oaa1K1ChJwtGsGjZ7REa87tITRL5LWJUoa+KOxBOyULBJIrdb092h6a1bEmsqFaHLv4VXdhBziBnSOWIHgv5rWXEJ9sP227463t/huJ3946u2dqiwY6GNeM/l36Zg594RFeyvGSOXytRlxKhOgU1ETuTUSWRCm0KbD+/V20x9LzzfB0RMN7WUASizNNX710hq68CtDwgNuX+GCwEXGpx7AJzGv5uqvahUXqpH/wA=", color);
                case "RecordVideo": return Decode(70, 70, "vVg/aypBEB+JBEQDMYWND0s/gWhhY8TaYOtTsDKF+Qh+AbvrrL3ivVI7IYUWxiqpQ0QLUyRpJIUiJEjwOTPnn1v3vDtd3hQXM7P7Y3b+7cwCCOTLau3h5Hsppe/JsK1lfeIegYKl5ly+f5fmzVLQGsNfndpDME2rfjmGt/zuFAPpveyVgIQf3WAgPYb3QBIfa+FbPZ+KBuT6BqKpfP1tvfIjIYgLXyz40uIea8MxeeLaenXBDMLcHz1iB8EU0X94xy5MgrFfY84wkGJj1mZ7qDDb5CHkHAQg9MC2WZvYy975c+4GBOD8L3vKcPgta+ISZAXD2pTpHz8F29jVcZhCrxR+FMVV8o4Lw24pRp6qrn5dUe40jgEB0HHvdJWaJXKYwzgRKUIhUgJo4V/tOBAADXe3wEf1JC5fEyw0uoPZbNBtFCwKShx3z303lIDS3Ml1FtsEXnRysjUeSs0sqVSXyJN9sRL0k5JldTJIG7/5PeGZJqso2tnewjzy2yP8pkTZ5b0MZLm8vxRXppA9nOA3KoI8G7sGtUw0EIhmagOD8SzCRJHLV4ZQ2c4MTZ7SW176ydBGOFQAmXzvCPhsk0XF5DlPhT0mhtb2uGZ+knif16IJrj9JIHjKCoVcvNgDWcGQNn1HKDliVfZBACokMoefBUqHDCuNZg+ZuOMAJUhqp0FKaTqsKafkKEVkvMhBAChuivYoVHhqVig1lOr2KF1kZKxQMijt2qOQzmJKbIgCfmCPMkOGxWVvBPzMHoWK+YUVygVKp//rRGqs27D3tOnyOjrqTL2PHEVNBqjJxkOV4Y5EjiqDmiqlqGIeUb3V3CSHb7UXh7eamhv21Nv+N/LbajqPLH5P7oIOd2RFnTsyvXi4I4OmLAgcExmkqapT5a5Zt90gpU3XrKaDP2WaoEmLpwkokyt77iebHm3kyUbRlLWe+HonTXyb6XPsZvqkCWt3+jSuj1MnYUVTuaIXAoBfKl4rVg6/VfByAmpecZCuSi0nL0qtQy9KRL4brT2yft0aSV+3/gE=", color);
                case "AttachClip": return Decode(64, 64, "3ZddSBRRFMevX6nQh+X3+gFlYFGkZqk9REZPfflgBEoPFRh9SWGgEJFEIFu6ZD0YSdZL9tCLRdjaWoFItBZbREmliYZGm7Xubh9IGut0zp3Zbe/snZm7+1bn6ZzzP7+d3bn3/meWkP8/Fuxu6x9xj9uv7k2JgF7aMS35Y7arOEw6tvGXFBxz1xaHgyf1Ser4sFwcTxukyEhTeWZSelnDS1q5Vgvjb3D+Y1WgsYk2JrLE8HQ6/SQ1qBV/HVv9YeC2BLZ7GZt7IsZJ9APojsYZ428Rv6/GCcnBBa3iEExkaOGEtIFwO3KcrAHFI4TH89UvoGXr4u8Q79HAyWMQt0SOk25Qt2njmQY46dHlFXye9gXwGKzXxIeM8IQZOMbzdXGrH0/mnPZKGBjSwE0s3uz7XRsyY4eJVl3cv7svQjHJu/xcgQjeitUL1UyeC5pdfHwYgXsMrjabtPdoo/k8PIvFL2A1VajC6aE+xcMXvkapm8WL2BnZEzq5376LwS1Yubm4jWsehxm8heJruTj3UOf+BGkgUamacdCjxnU8gaCvejOU4jwOelWPKj1LITmzoB1RinNh46QJtMFoOTdTfB0X1zrUqO6T03qKq86ngaXk46ZaRNMC/CXekrBwUoPfTU5tiJeysqEjoaXX02yZD9KtXFzHUqygV9DsIGTPVLihI5GnMLCBZlcga+DgVj2cvIKJVTS7CVl1sGQSwIkj4Ki4D4+G4gbP24eBm1aH05r4IesZ7id1BK5aDJkv4DkqRzIHbXImjoFwS06fQzpskvPsUFwy8/gSEL7Lt2gHDjmr4SzE7v/MeIJ8LvK4N+ATSDvllL4hSS6Hwy1x8FIuTt+KHslp3F0pKO4I4aQQ1e1yHnt2xk9PN8YI4fIzecxvX7kWJ46PmwMvikY4KfaxxpxaVJj8tzLEFb9v5msCOInDhZdaokKVaIsADif/K3W4VHU/q1cIh01EF9xTx1hs4okf2HUb44SsHKOLNmUpU5w4ZuMlL22NrhDACUnpVdbda7/R3t458E0pbaL/m6KOe6SQ8NRybqpWLDk9ydLOk2H9YYLXs8oOpx+eaK/QNm2dyNm860BNZbkpEvbfij8=", color);
                case "ChatEdit": return Decode(56, 56, "7da7TsMwFAZgkyZQLuUBOtMJAeIVkJBYInF5ng59hUJJmRASLJSRBbExsyFRVQgKL1B1YaM52OTi2LFzTsMCiH+ze77UsWL5MPZH01gpo5wzgE4JFwBP4/tu7XjwAZa8bMdF3jpzegCnqap2JjYkMoyq3CtoMS8I3JTdFSmA14QBNLOLPol+HlkSrfOLAdQl2wz5+NFfKtyQmF06cupQsFrxPiaskpl75hO70zMm9nJhesb4zLgEQ53bMzLM2RjirKzYKWxnmH6riFP/7S39VhGnLVKttDv93Yiuom8JzeUYzeUZyRkYxZkYwRkZ7swMdRaGugvSCci5A9oJ0N3Mg4Uhzhfs3MAQdwNw7xsU4mbfr7eMin6O/t1vcPweC+cpbFF1hHszyj4vfJJDyj0tstznhW05JvUFrLY34GXhRmYq7kMo6WYfhfU9Mreesgakz0oyOZrTV8/7Olu7lKTfXsX37sflEw==", color);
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
