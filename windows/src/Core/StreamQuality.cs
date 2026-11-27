using System;
using System.Collections.Generic;

namespace Duet
{
    static class StreamQuality
    {
        public static readonly Tuple<string, string>[] Choices = { Tuple.Create("Saver", "saver"), Tuple.Create("Balanced", "balanced"), Tuple.Create("High", "high") };

        public static readonly Dictionary<string, double> Scale = new Dictionary<string, double> { ["saver"] = 0.5, ["balanced"] = 1, ["high"] = 2 };
    }
}
