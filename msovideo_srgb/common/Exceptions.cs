using System;
using System.ComponentModel;

namespace msovideo_srgb
{
    public class ICCProfileException : FormatException
    {
        public ICCProfileException(string message) : base(message) { }
    }

    public class EDIDException : FormatException
    {
        public EDIDException(string message) : base(message) { }
    }

    public class DisplayNotFoundException : Exception
    {
        public DisplayNotFoundException() 
            : base($"Display not found") 
        { }
    }

    public class ColorProfileOperationException : Exception
    {
        public ColorProfileOperationException(string operation, string profilePath, int errorCode) 
            : base($"{operation} failed for '{profilePath}' with error {errorCode}: {new Win32Exception(errorCode).Message}")
        { }
    }

    public static class ExceptionText
    {
        // AggregateException.Message is only "One or more errors occurred."; show the causes.
        public static string Describe(Exception e)
        {
            if (e is AggregateException aggregate)
            {
                var messages = new System.Collections.Generic.List<string>();
                foreach (var inner in aggregate.Flatten().InnerExceptions)
                {
                    string message = Describe(inner);
                    if (!messages.Contains(message)) messages.Add(message);
                }
                if (messages.Count > 0) return string.Join("; ", messages);
            }
            return e?.Message ?? "";
        }
    }

    public class ExternalAPIException : Exception
    {
        public int? ErrorCode { get; }
        public ExternalAPIException(string message) : base(message) { }

        public ExternalAPIException(string function, int errorCode)
            : base($"{function} failed with error code {errorCode}")
        { ErrorCode = errorCode; }
    }
}
