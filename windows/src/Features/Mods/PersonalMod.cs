using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

namespace Duet
{
    sealed class ModKey
    {
        public readonly string Id;
        public readonly string Title;
        public readonly string Icon;
        public readonly string On;
        public readonly bool Tile;
        public readonly Geometry Glyph;

        public ModKey(Dictionary<string, object> written)
        {
            PersonalMod.Know(written, "id", "title", "icon", "on", "tile");
            Id = PersonalMod.Needed(written, "id");
            if (!Regex.IsMatch(Id, "^[a-z0-9-]+$")) throw new FormatException("The key id \"" + Id + "\" can only have small letters, digits and hyphens.");
            Title = PersonalMod.Needed(written, "title");
            Icon = PersonalMod.Needed(written, "icon");
            On = PersonalMod.Needed(written, "on");
            Tile = written.Bool("tile");
            Glyph = Design.Shared["Icon." + char.ToUpperInvariant(Icon[0]) + Icon.Substring(1)] as Geometry ?? throw new FormatException("Duet has no icon named \"" + Icon + "\".");
        }
    }

    sealed class PersonalMod
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string About;
        public readonly string Problem;
        public readonly string State;
        public readonly string Press;
        public readonly string Viewing;
        public readonly ModKey[] Keys = new ModKey[0];
        readonly Uri address;

        PersonalMod(DirectoryInfo folder)
        {
            Id = Name = folder.Name;
            try
            {
                var written = Json.Read(File.ReadAllText(Path.Combine(folder.FullName, "mod.json"))) ?? throw new FormatException("mod.json has to be one object.");
                Know(written, "name", "about", "address", "state", "press", "keys", "viewing");
                Name = Needed(written, "name");
                About = Needed(written, "about");
                var where = Needed(written, "address");
                if (!Regex.IsMatch(where, @"^http://(localhost|127\.0\.0\.1):\d+$") || !Uri.TryCreate(where, UriKind.Absolute, out address)) throw new FormatException("\"address\" has to be http://localhost: and a port.");
                Viewing = written.Str("viewing");
                if (!written.ContainsKey("keys")) return;
                State = Needed(written, "state");
                Press = Needed(written, "press");
                Keys = written.List("keys").Select(key => new ModKey(key)).ToArray();
            }
            catch (Exception error) when (error is FormatException || error is ArgumentException || error is InvalidOperationException || error is IOException || error is UnauthorizedAccessException)
            {
                Problem = error.Message;
            }
        }

        public static PersonalMod[] Installed()
        {
            var folder = new DirectoryInfo(Path.Combine(Log.DataDir, "mods"));
            return folder.Exists ? folder.GetDirectories().Select(mod => new PersonalMod(mod)).ToArray() : new PersonalMod[0];
        }

        public static string Needed(Dictionary<string, object> written, string field) =>
            string.IsNullOrWhiteSpace(written.Str(field)) ? throw new FormatException("\"" + field + "\" is missing.") : written.Str(field);

        public static void Know(Dictionary<string, object> written, params string[] fields)
        {
            if (written.Keys.Except(fields).FirstOrDefault() is string unknown) throw new FormatException("Duet does not know the field \"" + unknown + "\".");
        }

        public bool Running => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(listener => listener.Port == address.Port);

        public async Task<Dictionary<string, object>> Ask(string path, string body = null)
        {
            if (!Running) return null;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(address + path);
                request.Proxy = null;
                request.AllowAutoRedirect = false;
                using (new Timer(_ => request.Abort(), null, 20000, Timeout.Infinite))
                {
                    if (body != null)
                    {
                        request.Method = "POST";
                        var bytes = Encoding.UTF8.GetBytes(body);
                        using (var sending = await request.GetRequestStreamAsync()) sending.Write(bytes, 0, bytes.Length);
                    }
                    using (var response = await request.GetResponseAsync())
                    using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8)) return Json.Read(await reader.ReadToEndAsync());
                }
            }
            catch (Exception error) when (error is WebException || error is IOException || error is ArgumentException)
            {
                Log.Write("Mod " + Id + " " + path + ": " + Log.Describe(error));
                return null;
            }
        }
    }
}