using System.Globalization;

namespace RDF.VatSys.Plugin
{
    /// <summary>Turns the VSCS frequency in Hz into the usual MHz notation.</summary>
    internal static class FrequencyFormat
    {
        /// <summary>Shown when vatSys reported no frequency at all.</summary>
        internal const string Unknown = "---.---";

        internal static string Format(uint hertz)
        {
            if (hertz == 0)
            {
                return Unknown;
            }

            return (hertz / 1000000.0).ToString("000.000", CultureInfo.InvariantCulture);
        }
    }
}
