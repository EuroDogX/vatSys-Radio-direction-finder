using System;
using System.Reflection;

namespace RDF.VatSys.Plugin
{
    /// <summary>Name, version and licence information of the plugin.</summary>
    internal static class PluginInfo
    {
        internal const string Name = "Radio Direction Finder for vatSys";
        internal const string Licence = "GPL-3.0-or-later";
        internal const string LicenceNotice =
            "This program is free software: you can redistribute it and/or modify it under the terms " +
            "of the GNU General Public License as published by the Free Software Foundation, either " +
            "version 3 of the License, or (at your option) any later version.";

        internal static string Version
        {
            get
            {
                try
                {
                    var assembly = Assembly.GetExecutingAssembly();
                    var attribute = (AssemblyFileVersionAttribute)Attribute.GetCustomAttribute(
                        assembly, typeof(AssemblyFileVersionAttribute));
                    if (attribute != null && !string.IsNullOrEmpty(attribute.Version))
                    {
                        return attribute.Version;
                    }
                    return assembly.GetName().Version.ToString();
                }
                catch
                {
                    return "1.0.0.0";
                }
            }
        }

        /// <summary>One line summary used in the about box and the log header.</summary>
        internal static string Summary
        {
            get { return Name + " " + Version + " - " + Licence; }
        }
    }
}
