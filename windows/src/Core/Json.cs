using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Duet
{
    static class Json
    {
        public const int Depth = 200;

        [ThreadStatic]
        static JavaScriptSerializer writer;

        [ThreadStatic]
        static JavaScriptSerializer reader;

        public static string Write(object value) => (writer ?? (writer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = Depth })).Serialize(value);

        public static Dictionary<string, object> Read(string line) => (reader ?? (reader = new JavaScriptSerializer { RecursionLimit = Depth })).DeserializeObject(line) as Dictionary<string, object>;

        public static T Load<T>(string path) where T : class
        {
            if (!File.Exists(path)) return null;
            string problem;
            try
            {
                var value = new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));
                if (value != null) return value;
                problem = "empty";
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException || error.GetBaseException() is FormatException || error.GetBaseException() is OverflowException)
            {
                problem = Log.Describe(error);
            }
            var bad = path + ".bad";
            File.Delete(bad);
            File.Move(path, bad);
            Log.Write(Path.GetFileName(path) + " could not be read (" + problem + "), moved it to " + bad);
            return null;
        }

        public static void Save(string path, object value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = path + ".tmp";
            File.WriteAllText(temp, Write(value), Encoding.UTF8);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        public static Dictionary<string, object> Message(string type, params object[] fields) => Named("t", type, fields);

        public static Dictionary<string, object> Named(string key, object value, params object[] fields)
        {
            var named = new Dictionary<string, object> { { key, value } };
            for (int i = 0; i + 1 < fields.Length; i += 2) named[(string)fields[i]] = fields[i + 1];
            return named;
        }

        public static string Sorted(object value) => Write(InOrder(value));

        static object InOrder(object value) =>
            value is Dictionary<string, object> fields ? fields.OrderBy(field => field.Key, StringComparer.Ordinal).ToDictionary(field => field.Key, field => InOrder(field.Value))
            : value is object[] items ? items.Select(InOrder).ToArray()
            : value;

        public static IEnumerable<Dictionary<string, object>> List(this Dictionary<string, object> message, string key) =>
            message.TryGetValue(key, out var value) && value is object[] items ? items.OfType<Dictionary<string, object>>() : Enumerable.Empty<Dictionary<string, object>>();

        public static string Str(this Dictionary<string, object> message, string key) =>
            message.TryGetValue(key, out var value) && value != null ? Convert.ToString(value) : null;

        public static string Str(this Dictionary<string, object> message, string key, int maxLength) =>
            message.Str(key) is string text && text.Length > maxLength ? text.Substring(0, maxLength) : message.Str(key);

        public static long? Number(this Dictionary<string, object> message, string key, long min, long max)
        {
            if (!message.TryGetValue(key, out var value) || !(value is int || value is long || value is decimal || value is double)) return null;
            var number = Convert.ToDouble(value);
            return number >= min && number <= max ? (long?)number : null;
        }

        public static int? Int(this Dictionary<string, object> message, string key, int min = int.MinValue, int max = int.MaxValue) =>
            (int?)message.Number(key, min, max);

        public static long Long(this Dictionary<string, object> message, string key) =>
            message.Number(key, -(1L << 53), 1L << 53) ?? 0;

        public static bool Bool(this Dictionary<string, object> message, string key) =>
            message.TryGetValue(key, out var value) && value is bool flag && flag;
    }
}
