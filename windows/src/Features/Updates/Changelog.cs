using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Duet
{
    static class Changelog
    {
        static readonly Regex Heading = new Regex(@"(?m)^## (\d+\.\d+\.\d+) - (\d{4}-\d{2}-\d{2})[ \t]*$");
        static readonly Regex Continuation = new Regex(@"\n {2,}(?!(?:[-+*]|\d+\.) )(?=\S)");
        static readonly Regex InlineFormat = new Regex(@"\*\*(?<bold>[^*]+)\*\*|`(?<code>[^`]+)`");
        static readonly FontFamily CodeFont = new FontFamily("Consolas");

        public static StackPanel History()
        {
            string source;
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("CHANGELOG.md")))
                source = reader.ReadToEnd().Replace("\r\n", "\n");
            var releases = Heading.Matches(source);
            var history = new StackPanel();
            for (var i = 0; i < releases.Count; i++)
            {
                var heading = releases[i];
                var start = heading.Index + heading.Length;
                var end = i + 1 < releases.Count ? releases[i + 1].Index : source.Length;
                var notes = source.Substring(start, end - start).Trim();
                var disclosure = new Expander
                {
                    Header = "Duet " + heading.Groups[1].Value,
                    Tag = DateTime.ParseExact(heading.Groups[2].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d"),
                };
                disclosure.SetResourceReference(FrameworkElement.StyleProperty, "Disclosure");
                disclosure.Expanded += (sender, args) =>
                {
                    if (disclosure.Content == null) disclosure.Content = Notes(notes);
                };
                history.Children.Add(disclosure);
            }
            return history;
        }

        static TextBlock Notes(string notes)
        {
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
            text.SetResourceReference(FrameworkElement.StyleProperty, "Body");
            var lines = Continuation.Replace(notes, " ").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i != 0) text.Inlines.Add(new LineBreak());
                var line = lines[i];
                if (line.StartsWith("### "))
                {
                    text.Inlines.Add(new Run(line.Substring(4)) { FontWeight = FontWeights.SemiBold });
                    continue;
                }
                line = Regex.Replace(line, @"^( *)[-+*] ", "$1• ");
                var start = 0;
                foreach (Match match in InlineFormat.Matches(line))
                {
                    text.Inlines.Add(line.Substring(start, match.Index - start));
                    text.Inlines.Add(match.Groups["bold"].Success
                        ? new Run(match.Groups["bold"].Value) { FontWeight = FontWeights.SemiBold }
                        : new Run(match.Groups["code"].Value) { FontFamily = CodeFont });
                    start = match.Index + match.Length;
                }
                text.Inlines.Add(line.Substring(start));
            }
            return text;
        }
    }
}
