using System.Text.RegularExpressions;

namespace Duet
{
    sealed class RelayInvite
    {
        static readonly Regex Link = new Regex(@"^\s*(?:https?://|duet://join/)?(?<host>[a-z0-9](?:[a-z0-9.-]*[a-z0-9])?(?::\d{1,5})?)(?:/join)?/?#(?<code>[\w-]{22})\s*$", RegexOptions.IgnoreCase | RegexOptions.ECMAScript);

        public readonly string Host;
        public readonly string Code;

        RelayInvite(string host, string code)
        {
            Host = host;
            Code = code;
        }

        public static RelayInvite Parse(string link)
        {
            var match = Link.Match(link ?? "");
            return match.Success ? new RelayInvite(match.Groups["host"].Value.ToLowerInvariant(), match.Groups["code"].Value) : null;
        }
    }
}
