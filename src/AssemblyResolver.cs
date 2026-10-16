using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// Resolves the plugin's own dependencies (0Harmony.dll) from the plugin directory or
    /// from the vatSys installation directory, so the plugin keeps working no matter where
    /// the user dropped the files.
    /// </summary>
    internal static class AssemblyResolver
    {
        private static readonly object Sync = new object();
        private static bool _installed;

        internal static void Install()
        {
            lock (Sync)
            {
                if (_installed)
                {
                    return;
                }
                _installed = true;
            }

            try
            {
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            }
            catch
            {
                // Without the hook the runtime falls back to its own probing.
            }
        }

        /// <summary>The folder the plugin assembly sits in, or the current directory.</summary>
        internal static string AssemblyDirectory
        {
            get
            {
                try
                {
                    var location = Assembly.GetExecutingAssembly().Location;
                    if (!string.IsNullOrEmpty(location))
                    {
                        return Path.GetDirectoryName(location);
                    }
                }
                catch
                {
                    // fall through to the current directory
                }

                return Environment.CurrentDirectory;
            }
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            try
            {
                if (args == null || string.IsNullOrEmpty(args.Name))
                {
                    return null;
                }

                var simpleName = new AssemblyName(args.Name).Name;
                if (string.IsNullOrEmpty(simpleName))
                {
                    return null;
                }

                foreach (var directory in CandidateDirectories())
                {
                    if (string.IsNullOrEmpty(directory))
                    {
                        continue;
                    }

                    var candidate = Path.Combine(directory, simpleName + ".dll");
                    if (File.Exists(candidate))
                    {
                        return Assembly.LoadFrom(candidate);
                    }
                }
            }
            catch
            {
                // An unresolvable assembly simply stays unresolved.
            }

            return null;
        }

        private static IEnumerable<string> CandidateDirectories()
        {
            var directories = new List<string>();

            try
            {
                directories.Add(AssemblyDirectory);
            }
            catch
            {
                // ignored
            }

            try
            {
                var baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDirectory))
                {
                    directories.Add(baseDirectory);
                    directories.Add(Path.Combine(baseDirectory, "Plugins"));
                }
            }
            catch
            {
                // ignored
            }

            return directories;
        }
    }
}
