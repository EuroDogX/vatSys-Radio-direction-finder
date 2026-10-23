using System;
using System.Drawing;
using System.Windows.Forms;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// The on-demand readout for one control: it is shown when the control reports a click on the
    /// part of itself that carries a value, and it stays where it was put until it is dismissed.
    ///
    /// The window itself is <see cref="TooltipPopup"/>, shared by every readout. Nothing listens to
    /// the pointer here — a readout that appeared on hover got in the way on a busy screen, so the
    /// controls call <see cref="Show"/> from their own mouse handling instead.
    /// </summary>
    internal sealed class FollowTooltip
    {
        /// <summary>Offset from the click to the readout, so the cursor does not cover it.</summary>
        private const int OffsetX = 14;
        private const int OffsetY = 20;

        private readonly Control _owner;

        internal FollowTooltip(Control owner)
        {
            _owner = owner;
        }

        /// <summary>
        /// Shows the text next to the given point of the owner control, in the control's own
        /// coordinates.
        /// </summary>
        internal void Show(string text, Point controlPoint)
        {
            if (_owner == null || string.IsNullOrEmpty(text))
            {
                Hide();
                return;
            }

            var location = new Point(controlPoint.X + OffsetX, controlPoint.Y + OffsetY);
            TooltipPopup.ShowText(text, _owner, _owner.PointToScreen(location));
        }

        /// <summary>Hides the readout.</summary>
        internal void Hide()
        {
            TooltipPopup.HideText();
        }
    }
}
