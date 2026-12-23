using System;

namespace Duet
{
    sealed class StreamFailure : Exception
    {
        public readonly string Code;

        public StreamFailure(string code, string message) : base(message)
        {
            Code = code;
        }
    }
}
