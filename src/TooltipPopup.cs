using System;
using System.Drawing;
using System.Windows.Forms;
using vatsys;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// The floating readout that follows the pointer.
    ///
    /// This is a window of its own rather than a <see cref="ToolTip"/>: a native tooltip always
    /// fills its client area with its own background before it asks for the content, so while it is
    /// being moved along with the cursor the freshly exposed strip flashes that stock colour — the
    /// white box that showed through. A plain borderless form has no such pre-fill: everything in
    /// it is painted here, in one pass, with the same palette as the RX List.
    ///
    /// One instance is shared by every readout, because only one is ever visible at a time. It
    /// never takes the focus and never appears in the task bar or the Alt-Tab list.
    /// </summary>
    internal sealed class TooltipPopup : Form
    {
        /// <summary>Space between the border and the text, in pixels.</summary>
        private const int PaddingX = 4;
        private const int PaddingY = 2;

        /// <summary>Thickness of the border around the box, in pixels.</summary>
        private const int BorderWidth = 1;

        /// <summary>How long the readout stays up when the pointer stops moving.</summary>
        private const int HideDelayMilliseconds = 8000;

        /// <summary>WS_EX_NOACTIVATE: showing the window must not take the focus.</summary>
        private const int WsExNoActivate = 0x08000000;

        /// <summary>WS_EX_TOOLWINDOW: keep it out of the task bar and the Alt-Tab list.</summary>
        private const int WsExToolWindow = 0x00000080;

        private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                                                  TextFormatFlags.Left | TextFormatFlags.Top;

        /// <summary>Character appended when the real advance of a text is being measured.</summary>
        private const string Marker = "|";

        /// <summary>Measure against an unbounded box, so the text is never wrapped.</summary>
        private static readonly Size MeasureSize = new Size(int.MaxValue, int.MaxValue);

        private static TooltipPopup instance;
        private static bool unavailable;

        private readonly Timer hideTimer;

        private string text = string.Empty;
        private Font textFont;
        private Color background;
        private Color foreground;
        private Color border;

        private TooltipPopup()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            ControlBox = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(1, 1);

            // Painted in one pass: no background erase, no flicker of its own.
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint,
                true);

            ResolveStyle();

            hideTimer = new Timer();
            hideTimer.Interval = HideDelayMilliseconds;
            hideTimer.Tick += delegate { HideText(); };
        }

        /// <summary>Showing the readout must never pull the focus away from vatSys.</summary>
        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= WsExNoActivate | WsExToolWindow;
                return parameters;
            }
        }

        /// <summary>
        /// Shows the text at the given screen position, owned by the window the pointer is over so
        /// it stays on top of it.
        /// </summary>
        internal static void ShowText(string value, Control anchor, Point screenLocation)
        {
            if (string.IsNullOrEmpty(value))
            {
                HideText();
                return;
            }

            var popup = Ensure();
            if (popup == null)
            {
                return;
            }

            popup.ShowAt(value, anchor, screenLocation);
        }

        /// <summary>Hides the readout.</summary>
        internal static void HideText()
        {
            if (instance == null)
            {
                return;
            }

            try
            {
                instance.hideTimer.Stop();
                instance.Hide();
            }
            catch
            {
                // Nothing to do: it is already gone.
            }
        }

        private static TooltipPopup Ensure()
        {
            if (instance != null)
            {
                return instance;
            }

            if (unavailable)
            {
                return null;
            }

            try
            {
                instance = new TooltipPopup();
                return instance;
            }
            catch
            {
                unavailable = true;
                return null;
            }
        }

        private void ShowAt(string value, Control anchor, Point screenLocation)
        {
            text = value;

            var size = Measure(value);
            ClientSize = size;
            Location = ClampToScreen(screenLocation, size);

            // Owned by the RX List, so it is always drawn above it; a plain top level window could
            // end up behind the window it belongs to.
            var owner = anchor == null ? null : anchor.FindForm();
            if (owner != null && !ReferenceEquals(owner, this) && owner.Visible && !owner.IsDisposed)
            {
                try
                {
                    Owner = owner;
                }
                catch
                {
                    // Owning is a nicety; the readout still shows without it.
                }
            }

            if (!Visible)
            {
                try
                {
                    Show();
                }
                catch
                {
                    return;
                }
            }
            else
            {
                Invalidate();
            }

            hideTimer.Stop();
            hideTimer.Start();
        }

        private Size Measure(string value)
        {
            var font = textFont ?? SystemFonts.DefaultFont;

            // TextRenderer.MeasureText reports one extra character cell for this font: a single
            // character measures 16 px and every further one adds 8 px, so "126.700" comes out 64
            // px although the text only advances 56 px. That constant is what left a phantom space
            // on the right of the box. Measuring the same marker with and without the text cancels
            // it and leaves the real advance.
            var markerWidth = TextRenderer.MeasureText(Marker, font, MeasureSize, TextFlags).Width;
            var withMarker = TextRenderer.MeasureText(value + Marker, font, MeasureSize, TextFlags).Width;
            var textWidth = Math.Max(0, withMarker - markerWidth);

            // The measured height can come out one pixel shorter than the font's own line height,
            // which would clip the descenders, so the taller of the two is used.
            var measured = TextRenderer.MeasureText(value, font, MeasureSize, TextFlags);
            var textHeight = Math.Max(measured.Height, font.Height);

            return new Size(
                textWidth + BorderWidth * 2 + PaddingX * 2,
                textHeight + BorderWidth * 2 + PaddingY * 2);
        }

        /// <summary>Keeps the readout inside the screen the pointer is on.</summary>
        private static Point ClampToScreen(Point location, Size size)
        {
            try
            {
                var area = Screen.FromPoint(location).WorkingArea;
                var x = Math.Min(location.X, area.Right - size.Width);
                var y = Math.Min(location.Y, area.Bottom - size.Height);

                x = Math.Max(area.Left, x);
                y = Math.Max(area.Top, y);
                return new Point(x, y);
            }
            catch
            {
                return location;
            }
        }

        /// <summary>Reads the palette and the font once, with sane fallbacks outside vatSys.</summary>
        private void ResolveStyle()
        {
            // The same pair the RX List uses: the window background behind the interactive text,
            // plus a hairline border so the box still reads as a window on a busy radar screen.
            background = Colour(Colours.Identities.WindowBackground, SystemColors.Info);
            foreground = Colour(Colours.Identities.InteractiveText, SystemColors.InfoText);
            border = Colour(Colours.Identities.WindowBorder, SystemColors.ControlDark);

            try
            {
                textFont = MMI.eurofont_winsml;
            }
            catch
            {
                textFont = SystemFonts.DefaultFont;
            }
        }

        private static Color Colour(Colours.Identities identity, Color fallback)
        {
            try
            {
                return Colours.GetColour(identity);
            }
            catch
            {
                return fallback;
            }
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            var graphics = eventArgs.Graphics;

            using (var brush = new SolidBrush(background))
            {
                graphics.FillRectangle(brush, ClientRectangle);
            }

            using (var pen = new Pen(border))
            {
                graphics.DrawRectangle(
                    pen,
                    0,
                    0,
                    Math.Max(0, ClientSize.Width - 1),
                    Math.Max(0, ClientSize.Height - 1));
            }

            TextRenderer.DrawText(
                graphics,
                text,
                textFont ?? SystemFonts.DefaultFont,
                new Point(BorderWidth + PaddingX, BorderWidth + PaddingY),
                foreground,
                TextFlags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && hideTimer != null)
            {
                hideTimer.Stop();
                hideTimer.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
