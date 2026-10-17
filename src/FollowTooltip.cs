using System;
using System.Drawing;
using System.Windows.Forms;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// A tooltip that follows the pointer across one control.
    ///
    /// <see cref="ToolTip.Show(string, IWin32Window, int, int, int)"/> re-lays the little window
    /// out on every call, so it is only called when the pointer has moved far enough to matter;
    /// repainting for every pixel makes the tooltip flicker and lag behind the cursor.
    ///
    /// Both the frequency entries and the "Selected:" line use this, so the two hover readouts
    /// behave the same way.
    /// </summary>
    internal sealed class FollowTooltip
    {
        /// <summary>Offset from the pointer to the tooltip, so the cursor does not cover it.</summary>
        private const int OffsetX = 14;
        private const int OffsetY = 20;

        /// <summary>How far the pointer may move before the tooltip is moved with it.</summary>
        private const int Threshold = 4;

        private readonly ToolTip _tooltip;
        private readonly Control _owner;

        private int _x;
        private int _y;
        private bool _shown;

        internal FollowTooltip(ToolTip tooltip, Control owner)
        {
            _tooltip = tooltip;
            _owner = owner;
        }

        /// <summary>Shows the text at the pointer and keeps it there while the pointer moves.</summary>
        internal void Track(string text)
        {
            if (_tooltip == null || _owner == null || string.IsNullOrEmpty(text))
            {
                Hide();
                return;
            }

            var position = _owner.PointToClient(Cursor.Position);
            var x = position.X + OffsetX;
            var y = position.Y + OffsetY;

            if (_shown && Math.Abs(x - _x) < Threshold && Math.Abs(y - _y) < Threshold)
            {
                return;
            }

            _x = x;
            _y = y;
            _tooltip.Show(text, _owner, _x, _y, 8000);
            _shown = true;
        }

        /// <summary>Hides the tooltip and forgets its position.</summary>
        internal void Hide()
        {
            if (_shown && _tooltip != null && _owner != null)
            {
                _tooltip.Hide(_owner);
            }

            _shown = false;
        }
    }
}
