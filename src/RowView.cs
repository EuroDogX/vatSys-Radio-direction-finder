using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using vatsys;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// One entry of the RX LIST window, on a single line:
    ///
    ///     EGLL_DEL: BAW12
    ///     EGLL_2_GND: DLH766 CCA174
    ///
    /// The frequency name is on the left of the colon and the callsigns follow it. The first
    /// callsign shares the label line; every further callsign wraps onto its own line, aligned with
    /// the callsign column. The label column and each callsign slot are reserved by character count,
    /// so an ATC callsign gets exactly as much room as a pilot callsign.
    ///
    /// Text is drawn with <see cref="TextRenderer"/> and <see cref="TextFormatFlags.NoPadding"/>:
    /// <c>Graphics.DrawString</c> adds the font's own left side bearing, which made the text sit
    /// further from the window edge than the padding asked for.
    ///
    /// Everything uses the vatSys palette (<see cref="Colours.GetColour"/>) and the vatSys window
    /// font, so the window follows the active profile and colour scheme. Hovering shows the
    /// frequency itself.
    /// </summary>
    internal sealed class RowView : Control
    {
        /// <summary>
        /// Margin between the text and the panel edge. The panel already pads three pixels, so the
        /// frequency labels and the callsigns start three pixels in.
        /// </summary>
        internal const int LeftPadding = 0;

        /// <summary>
        /// Gap between the reserved label column and the first callsign. No space is inserted after
        /// the colon: the colon glyph carries its own right side bearing, so the callsign follows it
        /// directly.
        /// </summary>
        internal const int ColonGap = 0;

        /// <summary>Gap between two callsigns on the same line.</summary>
        internal const int CallsignGap = 8;

        /// <summary>
        /// Separator used between callsigns that share a line. The window keeps the width fixed, so
        /// several stations on one frequency are listed side by side and separated by this.
        /// </summary>
        internal const string CallsignSeparator = ",";

        /// <summary>Vertical padding above and below a text line.</summary>
        private const int VerticalPadding = 1;

        /// <summary>Offset from the pointer to the tooltip, so the cursor does not cover it.</summary>
        private const int TooltipOffsetX = 14;
        private const int TooltipOffsetY = 20;

        /// <summary>How far the pointer may move before the tooltip is moved with it.</summary>
        private const int TooltipFollowThreshold = 4;

        /// <summary>
        /// Characters reserved for the frequency label, the colon included, so the callsigns of
        /// every row start at the same column whatever the length of the names.
        /// </summary>
        internal const int LabelCharacters = 8;

        /// <summary>
        /// Characters reserved for each callsign: ATC and pilot callsigns get the same room.
        /// </summary>
        internal const int CallsignCharacters = 8;

        /// <summary>Shown where a callsign would be while nothing was ever heard.</summary>
        internal const string EmptyCallsigns = "--";

        /// <summary>
        /// Characters of room the window reserves by default: the label column (8), the gap and one
        /// callsign slot (8).
        /// </summary>
        internal const int DefaultCharacters = 17;

        /// <summary>Text flags shared by every draw call: no padding, no prefix handling.</summary>
        private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                                                  TextFormatFlags.Left | TextFormatFlags.Top;

        private readonly ToolTip _tooltip;
        private FrequencyBoard.Row _row;

        /// <summary>Where the tooltip was last put, relative to the start of the line.</summary>
        private int _tooltipX;
        private int _tooltipY;

        /// <summary>False until the first show, so the first move does not skip the update.</summary>
        private bool _tooltipShown;

        /// <summary>Width of the reserved label column, recomputed from the font.</summary>
        private static int _labelWidth = -1;

        /// <summary>Width of the reserved space for one callsign.</summary>
        private static int _callsignWidth = -1;

        /// <summary>Width of the window's default column layout.</summary>
        private static int _defaultWidth = -1;

        internal RowView(ToolTip tooltip)
        {
            _tooltip = tooltip;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            BackColor = Colour(Colours.Identities.WindowBackground);
            ForeColor = Colour(Colours.Identities.GenericText);
            Cursor = Cursors.Default;
        }

        /// <summary>The vatSys palette colour, with a sane fallback when the palette is missing.</summary>
        private static Color Colour(Colours.Identities identity)
        {
            try
            {
                return Colours.GetColour(identity);
            }
            catch
            {
                return SystemColors.ControlDark;
            }
        }

        /// <summary>Width of the reserved label column.</summary>
        internal static int LabelWidth
        {
            get { return _labelWidth; }
        }

        /// <summary>Width reserved for one callsign.</summary>
        internal static int CallsignWidth
        {
            get { return _callsignWidth; }
        }

        /// <summary>
        /// Measures the vatSys font once and derives the character based widths from it. Called by
        /// the window as soon as the font is available.
        /// </summary>
        internal static void MeasureColumns(Font font)
        {
            if (font == null)
            {
                return;
            }

            var perCharacter = TextRenderer.MeasureText("MMMMMMMMMM", font).Width / 10f;
            _labelWidth = (int)Math.Ceiling(perCharacter * LabelCharacters) + 1;
            _callsignWidth = (int)Math.Ceiling(perCharacter * CallsignCharacters) + 1;
            _defaultWidth = (int)Math.Ceiling(perCharacter * DefaultCharacters) + 1;
        }

        /// <summary>
        /// Grows the reserved columns so the real texts fit. vatSys names such as "EGLL_3_GND" are
        /// longer than the eight reserved characters, and a label must never run into the callsign
        /// column. The width is not widened for extra callsigns: those wrap onto their own lines.
        /// </summary>
        internal static void GrowColumns(Font font, IList<FrequencyBoard.Row> rows)
        {
            if (font == null || rows == null || _labelWidth < 0)
            {
                return;
            }

            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row == null)
                {
                    continue;
                }

                var label = TextRenderer.MeasureText(Label(row), font).Width + 1;
                if (label > _labelWidth)
                {
                    _labelWidth = label;
                }

                var callsigns = row.Callsigns;
                for (var j = 0; j < callsigns.Length; j++)
                {
                    var callsign = TextRenderer.MeasureText(callsigns[j], font).Width + 1;
                    if (callsign > _callsignWidth)
                    {
                        _callsignWidth = callsign;
                    }
                }
            }
        }

        /// <summary>Width the window needs for good columns, or 0 when nothing was measured yet.</summary>
        internal static int ContentWidth
        {
            get
            {
                if (_labelWidth < 0 || _callsignWidth < 0)
                {
                    return 0;
                }

                return LeftPadding + _labelWidth + ColonGap + _callsignWidth + LeftPadding;
            }
        }

        /// <summary>
        /// The width of the window: the reserved column layout, but never less than the 17
        /// character default.
        /// </summary>
        internal static int WindowContentWidth
        {
            get
            {
                var content = ContentWidth;
                return _defaultWidth > content ? _defaultWidth : content;
            }
        }

        /// <summary>
        /// How many text lines an entry needs when the callsigns are spread over several lines.
        /// The window decides this: it places callsigns side by side while they fit.
        /// </summary>
        internal static int LinesFor(int callsignCount)
        {
            return callsignCount <= 1 ? 1 : callsignCount;
        }

        /// <summary>Height of an entry that needs this many lines.</summary>
        internal static int HeightFor(Font font, int lineCount)
        {
            var line = font == null ? 14 : font.Height;
            var lines = lineCount < 1 ? 1 : lineCount;
            return lines * line + VerticalPadding * 2;
        }

        /// <summary>Height of a single line entry in this font.</summary>
        internal static int HeightFor(Font font)
        {
            return HeightFor(font, 1);
        }

        /// <summary>
        /// The width one callsign needs. Used by the window to decide how many of them fit next to
        /// the label before it has to wrap.
        /// </summary>
        internal static int CallsignSlotWidth(Font font, string callsign)
        {
            if (font == null || string.IsNullOrEmpty(callsign))
            {
                return _callsignWidth < 0 ? 0 : _callsignWidth;
            }

            var measured = TextRenderer.MeasureText(callsign, font).Width + 1;
            var reserved = _callsignWidth < 0 ? 0 : _callsignWidth;
            return measured > reserved ? measured : reserved;
        }

        /// <summary>
        /// The entry this control shows. The same control is reused for the same frequency, so only
        /// the text and the colours ever change and the row never flickers.
        /// </summary>
        internal FrequencyBoard.Row Row
        {
            get { return _row; }
            set
            {
                _row = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs eventArgs)
        {
            base.OnMouseEnter(eventArgs);

            var position = PointToClient(Cursor.Position);
            _tooltipX = position.X + TooltipOffsetX;
            _tooltipY = position.Y + TooltipOffsetY;
            _tooltipShown = false;

            ShowTooltip();
            Invalidate();
        }

        /// <summary>
        /// The tooltip follows the pointer: it is re-anchored whenever the mouse moves far enough
        /// to matter, so it stays next to the cursor instead of sitting under the entry.
        /// </summary>
        protected override void OnMouseMove(MouseEventArgs eventArgs)
        {
            base.OnMouseMove(eventArgs);

            var x = eventArgs.X + TooltipOffsetX;
            var y = eventArgs.Y + TooltipOffsetY;

            // A small dead zone: repainting for every pixel makes the tooltip flicker.
            if (_tooltipShown &&
                Math.Abs(x - _tooltipX) < TooltipFollowThreshold &&
                Math.Abs(y - _tooltipY) < TooltipFollowThreshold)
            {
                return;
            }

            _tooltipX = x;
            _tooltipY = y;
            ShowTooltip();
        }

        protected override void OnMouseLeave(EventArgs eventArgs)
        {
            base.OnMouseLeave(eventArgs);

            _tooltipShown = false;
            if (_tooltip != null)
            {
                _tooltip.Hide(this);
            }
            Invalidate();
        }

        /// <summary>Shows the frequency tooltip at the last pointer position.</summary>
        private void ShowTooltip()
        {
            if (_tooltip == null || _row == null)
            {
                return;
            }

            var text = _row.Tooltip;
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            _tooltip.Show(text, this, _tooltipX, _tooltipY, 8000);
            _tooltipShown = true;
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            var graphics = eventArgs.Graphics;

            using (var background = new SolidBrush(BackColor))
            {
                graphics.FillRectangle(background, ClientRectangle);
            }

            if (_labelWidth < 0)
            {
                // Not measured yet: fall back to the font metrics for this one paint.
                MeasureColumns(Font);
            }

            var lineHeight = Font == null ? 14 : Font.Height;

            if (_row == null)
            {
                TextRenderer.DrawText(graphics, "-:", Font, new Point(LeftPadding, VerticalPadding),
                    ForeColor, TextFlags);
                return;
            }

            var callsigns = _row.Callsigns;
            var callsignColumn = LeftPadding + _labelWidth + ColonGap;

            // First line: the frequency name and, right after it, the first callsign.
            TextRenderer.DrawText(graphics, Label(_row), Font, new Point(LeftPadding, VerticalPadding),
                ForeColor, TextFlags);

            if (callsigns.Length == 0)
            {
                // Nothing has ever been heard on this frequency.
                TextRenderer.DrawText(graphics, EmptyCallsigns, Font, new Point(callsignColumn, VerticalPadding),
                    Colour(Colours.Identities.NonInteractiveText), TextFlags);
                return;
            }

            var normal = ForeColor;
            var active = Colour(Colours.Identities.InteractiveText);

            var perLine = _row.PerLine;
            var line = 0;
            var column = 0;
            var used = 0;

            for (var i = 0; i < callsigns.Length; i++)
            {
                var callsign = callsigns[i];
                var colour = _row.IsCallsignActive(callsign) ? active : normal;

                if (perLine != null && line < perLine.Length && column >= perLine[line])
                {
                    // This line is full: the rest goes on the next one.
                    line++;
                    column = 0;
                    used = 0;
                }

                var x = callsignColumn + used;
                var y = VerticalPadding + line * lineHeight;

                TextRenderer.DrawText(graphics, callsign, Font, new Point(x, y), colour, TextFlags);

                var advance = TextRenderer.MeasureText(callsign, Font).Width + 1;

                // The separator only appears where the next callsign continues on the same line;
                // callsigns that wrapped start their line without one.
                var sameLineAfter = perLine == null || line >= perLine.Length || column + 1 < perLine[line];
                if (i + 1 < callsigns.Length && sameLineAfter)
                {
                    TextRenderer.DrawText(graphics, CallsignSeparator, Font,
                        new Point(x + advance, y), colour, TextFlags);
                    advance += TextRenderer.MeasureText(CallsignSeparator, Font).Width + 1;
                }

                used += advance + CallsignGap;
                column++;
            }
        }

        /// <summary>The label including the colon, so the callsigns always follow it.</summary>
        internal static string Label(FrequencyBoard.Row row)
        {
            if (row == null)
            {
                return "-:";
            }

            return (string.IsNullOrEmpty(row.Label) ? "-" : row.Label) + ":";
        }
    }
}
