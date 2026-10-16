using System;
using System.Windows.Forms;
using vatsys.Plugin;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// Adds the two RDF entries to the vatSys menu bar: the drawing switch under Tools and the
    /// RX List window under Windows. Neither carries a tooltip.
    /// </summary>
    internal static class MenuIntegration
    {
        private static ToolStripMenuItem _toggleItem;

        internal static void Install(RdfPlugin plugin)
        {
            if (plugin == null)
            {
                return;
            }

            try
            {
                _toggleItem = new ToolStripMenuItem("RDF");
                _toggleItem.CheckOnClick = true;
                _toggleItem.Checked = plugin.Enabled;
                _toggleItem.Click += delegate { plugin.SetEnabled(_toggleItem.Checked); };

                VatSysBridge.TryAddMenuItem(_toggleItem, CustomToolStripMenuItemCategory.Tools);

                // Registered under vatSys' own Windows menu, where its other windows live.
                var windowItem = new ToolStripMenuItem("RX List");
                windowItem.Click += delegate { plugin.ShowWindow(); };

                VatSysBridge.TryAddMenuItem(windowItem, CustomToolStripMenuItemCategory.Windows);
            }
            catch
            {
                // A menu that cannot be built must not take vatSys down.
            }
        }
    }
}
