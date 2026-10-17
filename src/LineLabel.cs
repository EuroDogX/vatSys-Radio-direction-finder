using System;
using System.Drawing;
using System.Windows.Forms;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// A single line of text drawn exactly like <see cref="RowView"/> draws its entries: with
    /// <see cref="TextRenderer"/> and <see cref="TextFormatFlags.NoPadding"/>, starting at the
    /// given x.
    ///
    /// A plain <see cref="Label"/> cannot do this: it adds the font's own padding, so text placed
    /// at the same x as a row would sit a few pixels further right. That is why the "Selected:"
    /// line uses this control and lines up with the frequency labels below it.
    /// </summary>
    internal sealed class LineLabel : Control
    {
        /// <summary>Text flags shared with the rows: no padding, no prefix handling.</summary>
        private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                                                  TextFormatFlags.Left | TextFormatFlags.Top;

        /// <summary>Flags for a centred single line.</summary>
        private const TextFormatFlags CentreFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                                                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                                    TextFormatFlags.SingleLine;

        private string _text = string.Empty;
        private int _leftPadding;
        private bool _centred;
        private FollowTooltip _follow;
        private string _hoverText;
        private Rectangle _hoverArea;
        private bool _hasHoverArea;

        internal LineLabel()
        {
            // SupportsTransparentBackColor is required before BackColor may be set to Transparent:
            // without it the assignment throws "Control does not support transparent background
            // colors", which is what stopped the window from opening.
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);

            // The header panel paints behind this control.
            BackColor = Color.Transparent;
        }

        /// <summary>
        /// The text shown next to the pointer while it is over this line, or null for no readout.
        /// The readout follows the pointer, exactly like the frequency entries' one.
        /// </summary>
        internal string HoverText
        {
            get { return _hoverText; }
            set { _hoverText = value; }
        }

        /// <summary>Enables the hovering readout. Without this call nothing is shown.</summary>
        internal void EnableTooltip(ToolTip tooltip)
        {
            _follow = new FollowTooltip(tooltip, this);
        }

        /// <summary>
        /// Restricts the readout to one span of the line, in control coordinates. The line as a
        /// whole keeps the full window width, so without this the readout would appear anywhere on
        /// it; with it only the part that carries the value reacts, which is what the mouse should
        /// find.
        ///
        /// A null or empty span removes the restriction.
        /// </summary>
        internal void SetHoverSpan(int left, int width)
        {
            if (width <= 0)
            {
                _hasHoverArea = false;
                _hoverArea = Rectangle.Empty;
                return;
            }

            _hoverArea = new Rectangle(left, 0, width, Math.Max(1, Height));
            _hasHoverArea = true;
        }

        protected override void OnMouseEnter(EventArgs eventArgs)
        {
            base.OnMouseEnter(eventArgs);
            TrackTooltip();
        }

        protected override void OnMouseMove(MouseEventArgs eventArgs)
        {
            base.OnMouseMove(eventArgs);
            TrackTooltip();
        }

        protected override void OnMouseLeave(EventArgs eventArgs)
        {
            base.OnMouseLeave(eventArgs);
            if (_follow != null)
            {
                _follow.Hide();
            }
        }

        private void TrackTooltip()
        {
            if (_follow == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(_hoverText))
            {
                _follow.Hide();
                return;
            }

            // Only the span that carries the value reacts; the rest of the line stays inert.
            if (_hasHoverArea && !_hoverArea.Contains(PointToClient(Cursor.Position)))
            {
                _follow.Hide();
                return;
            }

            _follow.Track(_hoverText);
        }

        /// <summary>The line to draw.</summary>
        internal string Line
        {
            get { return _text; }
            set
            {
                if (_text == value)
                {
                    return;
                }

                _text = value ?? string.Empty;
                Invalidate();
            }
        }

        /// <summary>Extra pixels before the text, on top of the control's own position.</summary>
        internal int LeftPadding
        {
            get { return _leftPadding; }
            set
            {
                if (_leftPadding == value)
                {
                    return;
                }

                _leftPadding = value;
                Invalidate();
            }
        }

        /// <summary>True to centre the line horizontally instead of starting at the left.</summary>
        internal bool Centred
        {
            get { return _centred; }
            set
            {
                if (_centred == value)
                {
                    return;
                }

                _centred = value;
                Invalidate();
            }
        }

        /// <summary>
        /// The parent paints behind this control, so the default background handling is used: with
        /// a transparent BackColor WinForms asks the parent to paint that area.
        /// </summary>
        protected override void OnPaintBackground(PaintEventArgs eventArgs)
        {
            base.OnPaintBackground(eventArgs);
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            if (string.IsNullOrEmpty(_text))
            {
                return;
            }

            if (_centred)
            {
                // TextRenderer with VerticalCenter keeps the line in the middle of the control, so
                // a placeholder occupies exactly the space of one entry.
                TextRenderer.DrawText(eventArgs.Graphics, _text, Font, ClientRectangle, ForeColor, CentreFlags);
                return;
            }

            TextRenderer.DrawText(eventArgs.Graphics, _text, Font,
                new Point(_leftPadding, (Height - Font.Height) / 2), ForeColor, TextFlags);
        }
    }
}
