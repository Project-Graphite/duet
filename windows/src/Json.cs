using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Duet
{
    static class Json
    {
        public static string Write(object value) => new JavaScriptSerializer().Serialize(value);

        public static Dictionary<string, object> Read(string line) => new JavaScriptSerializer().DeserializeObject(line) as Dictionary<string, object>;

        public static Dictionary<string, object> Message(string type, params object[] fields)
        {
            var message = new Dictionary<string, object> { { "t", type } };
            for (int i = 0; i + 1 < fields.Length; i += 2) message[(string)fields[i]] = fields[i + 1];
            return message;
        }

        public static string Str(this Dictionary<string, object> message, string key) =>
            message.TryGetValue(key, out var value) && value != null ? Convert.ToString(value) : null;

        public static int? Int(this Dictionary<string, object> message, string key) =>
            message.TryGetValue(key, out var value) && value != null ? Convert.ToInt32(value) : (int?)null;

        public static long Long(this Dictionary<string, object> message, string key) =>
            message.TryGetValue(key, out var value) && value != null ? Convert.ToInt64(value) : 0;

        public static bool Bool(this Dictionary<string, object> message, string key) =>
            message.TryGetValue(key, out var value) && value is bool flag && flag;
    }
}
