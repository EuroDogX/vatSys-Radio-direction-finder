using System.ComponentModel.Composition;
using vatsys;
using vatsys.Plugin;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// vatSys plugin entry point.
    ///
    /// vatSys discovers plugins through MEF, so this class must stay public, keep a public
    /// parameterless constructor and be exported as <see cref="IPlugin"/>. The constructor is
    /// the only initialisation hook this vatSys version offers.
    ///
    /// The plugin is deliberately not configurable: there is no settings file, no settings window
    /// and no log. The only user facing control is the RDF drawing switch in the Tools menu.
    /// </summary>
    [Export(typeof(IPlugin))]
    public sealed class RdfPlugin : IPlugin
    {
        internal const string PluginName = "Radio Direction Finder";

        private const int RefreshIntervalMilliseconds = 100;

        private static RdfPlugin _instance;

        // Runs before the constructor body, so 0Harmony.dll can be resolved from the
        // plugin directory before any Harmony type is touched.
        private static readonly bool ResolverInstalled = InstallResolver();

        private RdfWindow _window;

        /// <summary>
        /// Off by default: the window is opened on request and then behaves like an ordinary
        /// window. The T button in the window turns the keep-above behaviour on.
        /// </summary>
        private bool _keepWindowAbove;

        public RdfPlugin()
        {
            _instance = this;
            Enabled = true;

            try
            {
                Tracker = new TransmissionTracker();
                Tracker.Configure(RefreshIntervalMilliseconds);

                VatSysBridge.Initialise();

                RdfRenderer.Install();
                MenuIntegration.Install(this);

                // Reads the VSCS list once so a failure is known before the window is opened.
                VscsBridge.Initialise();
            }
            catch
            {
                // A plug-in that cannot finish starting must never take vatSys down with it.
            }
        }

        internal static RdfPlugin Instance
        {
            get { return _instance; }
        }

        private static bool InstallResolver()
        {
            try
            {
                AssemblyResolver.Install();
            }
            catch
            {
                // ignored
            }
            return true;
        }

        public string Name
        {
            get { return PluginName; }
        }

        /// <summary>Drawing master switch, driven by the RDF entry of the Tools menu.</summary>
        internal bool Enabled { get; private set; }

        internal TransmissionTracker Tracker { get; private set; }

        public void OnFDRUpdate(FDP2.FDR updated)
        {
            // The RDF data comes from the AFV/VSCS frequency state, so nothing to do here.
        }

        public void OnRadarTrackUpdate(RDP.RadarTrack updated)
        {
            // The RDF data comes from the AFV/VSCS frequency state, so nothing to do here.
        }

        internal void SetEnabled(bool enabled)
        {
            Enabled = enabled;
        }

        /// <summary>
        /// Whether the RX List window is kept above the vatSys windows. Off by default; the small T
        /// button in the window switches it, because keeping a window in front is a matter of taste.
        /// </summary>
        internal bool KeepWindowAbove
        {
            get { return _keepWindowAbove; }
            set { _keepWindowAbove = value; }
        }

        /// <summary>
        /// Opens (or brings forward) the frequencies window. The window is a vatSys BaseForm and is
        /// shown the way vatSys shows its own tool windows, so it comes up where they do and stays
        /// in front of the radar screen (see <see cref="MainWindow"/> for why no owner is set).
        /// </summary>
        internal void ShowWindow()
        {
            try
            {
                if (_window == null || _window.IsDisposed)
                {
                    _window = new RdfWindow(this);
                }

                MainWindow.ShowLikeVatSys(_window);

                // Bringing the window forward is a nicety: it must never be the reason the window
                // stays hidden, so a failure here is ignored and the window is still shown.
                try
                {
                    _window.BringToFront();
                    MainWindow.Raise(_window);
                }
                catch
                {
                    // ignored
                }

                // Last resort: whatever went wrong before, an invisible window is not acceptable.
                if (!_window.Visible)
                {
                    _window.Show();
                }
            }
            catch
            {
                // Nothing else can be done here; the window simply stays closed.
            }
        }
    }
}
