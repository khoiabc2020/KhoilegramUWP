using System;
using System.Globalization;
using Telegram.Td.Api;
using Windows.UI.Xaml.Data;

namespace Khoilegram.Converters
{
    public class InitialNameStringConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            return Convert(value);
        }

        public static string Convert(object value)
        {
            if (value == null)
            {
                return null;
            }

            var word1 = string.Empty;
            var word2 = string.Empty;

            if (value is User user)
            {
                word1 = user.FirstName ?? string.Empty;
                word2 = user.LastName ?? string.Empty;
            }
            else if (value is Chat chat)
            {
                var words = chat.Title.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 1 && (chat.Type is ChatTypePrivate || chat.Type is ChatTypeSecret))
                {
                    word1 = words[0];
                    word2 = words[words.Length - 1];
                }
                else if (words.Length > 0)
                {
                    word1 = words[0];
                }
            }
            else if (value is ChatInviteLinkInfo info)
            {
                var words = info.Title.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 0)
                {
                    word1 = words[0];
                }
            }
            else if (value is string str)
            {
                var words = str.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 1)
                {
                    word1 = words[0];
                    word2 = words[words.Length - 1];
                }
                else if (words.Length == 1)
                {
                    word1 = words[0];
                }
            }

            return Convert(word1, word2);
        }

        public static string Convert(string title)
        {
            return FirstInitial(title).ToUpperInvariant();
        }

        public static string Convert(string word1, string word2)
        {
            return (FirstInitial(word1) + FirstInitial(word2)).ToUpperInvariant();
        }

        private static string FirstInitial(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            var elements = StringInfo.GetTextElementEnumerator(name);
            while (elements.MoveNext())
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(name, elements.ElementIndex);
                switch (category)
                {
                    case UnicodeCategory.UppercaseLetter:
                    case UnicodeCategory.LowercaseLetter:
                    case UnicodeCategory.TitlecaseLetter:
                    case UnicodeCategory.ModifierLetter:
                    case UnicodeCategory.OtherLetter:
                    case UnicodeCategory.DecimalDigitNumber:
                        return elements.GetTextElement();
                }
            }

            return string.Empty;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotSupportedException();
        }
    }
}
