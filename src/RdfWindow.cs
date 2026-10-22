using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using vatsys;

namespace RDF.VatSys.Plugin
{
    /// <summary>
    /// The RX LIST window: one row per frequency the controller has added to VSCS, with the
    /// frequency name on the left and the callsigns being received on the right.
    ///
    ///     EGLL_DEL:          CCA174
    ///     EGLL_2_GND:        --------
    ///
    /// A row is created as soon as the frequency is in the VSCS list and stays there for as long
    /// as the frequency is; the callsigns of the last transmission stay on the row, so it only
    /// changes from highlighted back to normal when the pilot stops talking instead of going
    /// blank. Hovering a row shows the frequency itself.
    ///
    /// It derives from <see cref="vatsys.BaseForm"/> and uses the standard Windows theme colours
    /// and the default font, so it looks like the rest of vatSys and the other plugins rather than
    /// carrying a palette of its own.
    /// </summary>
    internal sealed class RdfWindow : BaseForm
    {
        private const int RefreshIntervalMilliseconds = 100;
        private const int RowGap = 1;
        private const int PanelPadding = 3;

        /// <summary>The window is always this wide; callsigns wrap rather than widen it.</summary>
        private const int ClientWidth = 220;

        /// <summary>Extra pixels before the "SELECTED:" text, on top of the entry column.</summary>
        private const int SelectedLeftPadding = 3;

        /// <summary>The caption in front of the selected callsign, including its trailing space.</summary>
        private const string SelectedCaption = "SELECTED: ";

        private readonly RdfPlugin _plugin;
        private readonly FrequencyBoard _board = new FrequencyBoard();
        private readonly ToolTip _tooltip = new ToolTip();
        private readonly List<RowView> _rowViews = new List<RowView>();

        private Panel _rows;
        private LineLabel _placeholder;
        private LineLabel _choosed;
        private Label _aboveToggle;
        private Panel _separator;
        private Timer _timer;
        private Timer _aboveTimer;
        private bool _suppressResize;

        internal RdfWindow(RdfPlugin plugin)
        {
            _plugin = plugin;

            // The floating tooltip follows the profile too: Window Backgrounds behind Interactive Text,
            // the same pair the window itself uses, rather than the system's yellow tooltip.
            try
            {
                _tooltip.BackColor = Colours.GetColour(Colours.Identities.WindowBackground);
                _tooltip.ForeColor = Colours.GetColour(Colours.Identities.InteractiveText);
            }
            catch
            {
            }

            // The native vatSys window chrome: BaseForm already applies the vatSys window
            // background, border, title and button colours plus the vatSys window font, so no
            // colour or font is set here.
            Text = "RX List";
            ClientSize = new Size(ClientWidth, 120);

            // One font for every text in this window, taken from the vatSys BaseForm, so the
            // Selected line, the frequency entries and the placeholders are all the same size.
            Font = SystemFonts.DefaultFont;
            try
            {
                Font = MMI.eurofont_winsml;
            }
            catch
            {
                // Keep the default font when the vatSys one cannot be had.
            }

            // The size follows the shown entries, so the window must not be resizeable by hand.
            // BaseForm derives its resize handles from FormBorderStyle, not from Resizeable
            // (Resizeable only draws the size grip in the corner), so both are turned off.
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Resizeable = false;

            // A middle click must not close the window. BaseForm ships with MiddleClickClose on,
            // and it fires in two places: OnPreviewClientMouseUp for the client area and
            // OnNonClientMouseDown for the title bar (BaseForm.cs:400-412, 700-706). The RX List is
            // a passive display, so a stray middle click — the same button that pans the radar
            // screen — must never take it away. Closing stays on the title bar X, and minimising on
            // the minimise button.
            MiddleClickClose = false;

            // The title bar carries a close button and a minimise button: BaseForm paints them and
            // minimises the window itself, no extra wiring needed.
            HasCloseButton = true;
            HasMinimizeButton = true;
            HasMaximizeButton = false;
            HideOnClose = true;

            // No owner and no TopMost: the window is a vatSys BaseForm, and vatSys places it like
            // one of its own windows. Staying in front is handled by lifting it back into the
            // normal z-order band while a vatSys window is above it.
            ShowInTaskbar = true;

            BuildLayout();
            UpdateAboveToggle();
            RefreshFromVscs();

            _timer = new Timer();
            _timer.Interval = RefreshIntervalMilliseconds;
            _timer.Tick += delegate { RefreshFromVscs(); };
            _timer.Start();

            // Keeps this window above vatSys' own windows without being topmost over the whole
            // desktop, which is how the other plugins do it.
            _aboveTimer = new Timer();
            _aboveTimer.Interval = 200;
            _aboveTimer.Tick += delegate { KeepAboveVatSys(); };
            _aboveTimer.Start();
        }

        /// <summary>
        /// If a window of this process sits above this one in the z-order, this one is put back at
        /// the top of the ordinary band, without being activated. Never TopMost: a topmost window
        /// would float above every other application instead of only above vatSys.
        /// </summary>
        private void KeepAboveVatSys()
        {
            if (!Visible || !IsHandleCreated || _suppressResize)
            {
                return;
            }

            // The T button can turn this off, in which case the window behaves like any other.
            var plugin = _plugin;
            if (plugin != null && !plugin.KeepWindowAbove)
            {
                return;
            }

            try
            {
                if (MainWindow.IsVatSysWindowAbove(this))
                {
                    MainWindow.Raise(this);
                }
            }
            catch
            {
                // The window simply stays where Windows put it.
            }
        }

        private void BuildLayout()
        {
            // AutoScroll is deliberately off: it is what briefly showed a scroll bar while a new
            // frequency was being laid out. The window is sized to its content instead, and VSCS
            // holds at most eight frequencies (Audio.cs caps it), so it always fits.
            _rows = new Panel();
            _rows.AutoScroll = false;
            _rows.Dock = DockStyle.Fill;
            _rows.BackColor = Colours.GetColour(Colours.Identities.WindowBackground);
            _rows.Padding = new Padding(PanelPadding, PanelPadding, PanelPadding, PanelPadding);

            // Shown instead of an empty box, so it is obvious whether VSCS holds no frequency or the
            // list could not be read at all. It is a LineLabel, not a Label: a Label renders with
            // GDI+ and would come out at a different size than the frequency entries, which are
            // drawn with the GDI TextRenderer.
            _placeholder = new LineLabel();
            _placeholder.Line = "VSCS NO FREQ";
            _placeholder.Centred = true;
            // No Dock: the placeholder is placed by LayoutRows to exactly one entry's height. A dock
            // would override that and let it fill the whole panel.
            _placeholder.ForeColor = Colours.GetColour(Colours.Identities.NonInteractiveText);
            _placeholder.Visible = false;

            // The header line: "SELECTED: <aircraft>" on the left, the small T button on the right.
            var header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 17;
            header.BackColor = Colours.GetColour(Colours.Identities.WindowBackground);

            // A LineLabel, not a Label: it starts its text at x = 0 with NoPadding, exactly like a
            // frequency entry does, so "Selected:" lines up with the labels below it.
            _choosed = new LineLabel();
            _choosed.Line = SelectedCaption + RowView.EmptyCallsigns;
            _choosed.Dock = DockStyle.Fill;
            _choosed.LeftPadding = SelectedLeftPadding;
            _choosed.ForeColor = Colours.GetColour(Colours.Identities.NonInteractiveText);
            // Hovering the line shows the selected callsign, exactly like an entry shows its
            // frequency.
            _choosed.EnableTooltip(_tooltip);

            _aboveToggle = new Label();
            _aboveToggle.Text = AboveText;
            _aboveToggle.Dock = DockStyle.Right;
            _aboveToggle.Width = 16;
            _aboveToggle.ForeColor = Colours.GetColour(Colours.Identities.InteractiveText);
            _aboveToggle.BackColor = Colours.GetColour(Colours.Identities.WindowBackground);
            _aboveToggle.TextAlign = ContentAlignment.MiddleCenter;
            _aboveToggle.Cursor = Cursors.Hand;
            _aboveToggle.Click += delegate { ToggleAbove(); };

            // Added fill first, then right: the button sits at the right edge of the header.
            header.Controls.Add(_choosed);
            header.Controls.Add(_aboveToggle);

            // A one pixel rule that separates the header from the frequencies.
            _separator = new Panel();
            _separator.Dock = DockStyle.Top;
            _separator.Height = 1;
            _separator.BackColor = Colours.GetColour(Colours.Identities.WindowBorder);

            // Added back to front: the fill first, then the bottom, then the top most last, so the
            // docking order is header, rule, list.
            Controls.Add(_rows);
            Controls.Add(_separator);
            Controls.Add(header);
            _rows.Controls.Add(_placeholder);
        }

        /// <summary>The T button. Only its colour changes with the state, not the letter.</summary>
        private const string AboveText = "T";

        /// <summary>Switches whether the window is kept above the vatSys windows.</summary>
        private void ToggleAbove()
        {
            var plugin = _plugin;
            if (plugin == null)
            {
                return;
            }

            plugin.KeepWindowAbove = !plugin.KeepWindowAbove;
            UpdateAboveToggle();
            KeepAboveVatSys();
        }

        /// <summary>Shows the keep-above state on the T button: the colour, not the letter.</summary>
        private void UpdateAboveToggle()
        {
            var plugin = _plugin;
            var on = plugin == null || plugin.KeepWindowAbove;

            _aboveToggle.Text = AboveText;
            _aboveToggle.ForeColor = on
                ? Colours.GetColour(Colours.Identities.InteractiveText)
                : Colours.GetColour(Colours.Identities.NonInteractiveText);
        }

        /// <summary>
        /// Refreshes the "SELECTED:" line. The text carries the callsign and the colour carries
        /// whether anything is selected at all: with nothing selected the line is drawn in the
        /// non-interactive colour, exactly like the T button while keep-above is off.
        ///
        /// Hovering the callsign field itself reads out the pilot's real name — the same name
        /// vatSys shows in its Supervisor Help window — because the callsign is already on the
        /// line. The rest of the line (the "SELECTED:" caption and the empty space to its right)
        /// stays inert.
        /// </summary>
        private void UpdateChoosed()
        {
            var callsign = VatSysBridge.GetSelectedTrackCallsign();
            var selected = !string.IsNullOrEmpty(callsign);

            // The text and the colour are updated independently: the colour must change even when
            // the text does not (a callsign can be lost while the text stays the same shape).
            var line = SelectedCaption + (selected ? callsign : RowView.EmptyCallsigns);
            _choosed.Line = line;
            _choosed.ForeColor = selected
                ? Colours.GetColour(Colours.Identities.InteractiveText)
                : Colours.GetColour(Colours.Identities.NonInteractiveText);

            if (!selected)
            {
                _choosed.HoverText = null;
                _choosed.SetHoverSpan(0, 0);
                return;
            }

            // The pilot name is the useful readout here; when the aircraft has no online pilot (a
            // prefile, or a non-network track) the callsign is shown so hovering is never dead.
            var pilotName = VatSysBridge.GetSelectedTrackPilotName();
            _choosed.HoverText = string.IsNullOrEmpty(pilotName) ? callsign : pilotName;

            // The readout reacts to the callsign characters only, not to the whole line.
            //
            // The callsign always sits at the end of the line, so its left edge is derived from the
            // end: full width minus callsign width. Measuring the caption on its own would be
            // wrong, because TextRenderer drops the width of the trailing space after "SELECTED:".
            var callsignWidth = MeasureText(callsign);
            var callsignLeft = MeasureText(line) - callsignWidth;
            _choosed.SetHoverSpan(SelectedLeftPadding + callsignLeft, callsignWidth);
        }

        /// <summary>
        /// Width of a text in the font this window actually draws with, measured exactly the way
        /// <see cref="LineLabel"/> draws it: <see cref="TextRenderer"/> with no padding. A
        /// <c>Graphics.MeasureString</c> based measurement is a few pixels wider and would put the
        /// hover area off the characters.
        /// </summary>
        private int MeasureText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            var font = _choosed == null ? Font : _choosed.Font;
            return TextRenderer.MeasureText(
                text,
                font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
        }

        /// <summary>Reads the VSCS frequency list and brings the rows in line with it.</summary>
        internal void RefreshFromVscs()
        {
            try
            {
                var snapshot = VscsBridge.Read();
                _board.Apply(snapshot);
                SyncRows();
                UpdateChoosed();
            }
            catch
            {
                // Stop polling rather than throwing on every tick.
                try
                {
                    _timer.Stop();
                }
                catch
                {
                    // ignored
                }
            }
        }

        /// <summary>
        /// Creates one row control per shown frequency and reuses it, so a row is only ever added
        /// when the frequency becomes active in VSCS and removed when it is switched off or taken
        /// out.
        /// </summary>
        private void SyncRows()
        {
            var rows = _board.Rows;

            while (_rowViews.Count > rows.Count)
            {
                var last = _rowViews[_rowViews.Count - 1];
                _rowViews.RemoveAt(_rowViews.Count - 1);
                _rows.Controls.Remove(last);
                last.Dispose();
            }

            for (var i = 0; i < rows.Count; i++)
            {
                RowView view;
                if (i < _rowViews.Count)
                {
                    view = _rowViews[i];
                }
                else
                {
                    view = new RowView(_tooltip);
                    _rowViews.Add(view);
                    _rows.Controls.Add(view);
                }

                // Assigning the same row again only repaints it, which is the common case.
                view.Row = rows[i];
            }

            LayoutRows();

            // The placeholder takes the top of the panel, one entry high; the entries below it are
            // placed by LayoutRows.
            _placeholder.Visible = rows.Count == 0;
            if (_placeholder.Visible)
            {
                _placeholder.Centred = true;

                if (!string.IsNullOrEmpty(VscsBridge.LastProblem))
                {
                    // The VSCS list could not be read at all.
                    _placeholder.Line = "VSCS NO DATA";
                }
                else if (_board.TotalFrequencies == 0)
                {
                    _placeholder.Line = "VSCS NO FREQ";
                }
                else
                {
                    // Frequencies are in VSCS but none of them is switched on for RX or TX.
                    _placeholder.Line = "NO RX/TX SWITCHED";
                }

                _placeholder.BringToFront();
            }
        }

        /// <summary>
        /// Places the entries one under the other, decides how many callsigns share a line, and
        /// sizes the window height to the content.
        ///
        /// The width is always <see cref="ClientWidth"/>. Callsigns of one frequency sit side by
        /// side, separated by a comma, for as many as fit in that width; only the rest wraps onto
        /// the next line.
        ///
        /// The whole pass runs inside SuspendLayout/ResumeLayout with the client size set before
        /// the entries are placed, so nothing is ever momentarily too large for the panel — that is
        /// what made a scroll bar flash while a frequency was being added.
        /// </summary>
        private void LayoutRows()
        {
            if (_suppressResize || !IsHandleCreated || WindowState == FormWindowState.Minimized)
            {
                // A minimised window reports a meaningless client size, so it is left alone; the
                // restore raises OnResize and the layout runs then.
                return;
            }

            var font = _rowViews.Count > 0 ? _rowViews[0].Font : Font;
            var rowHeight = RowView.HeightFor(font, 1);
            var lineHeight = font == null ? 14 : font.Height;

            _suppressResize = true;
            SuspendLayout();
            _rows.SuspendLayout();

            try
            {
                RowView.MeasureColumns(font);
                RowView.GrowColumns(font, _board.Rows);

                // The label column is fixed; the callsign part starts right after the colon.
                var labelColumn = RowView.LabelWidth + RowView.ColonGap;
                var available = ClientWidth - PanelPadding * 2 - labelColumn;

                // 1. How the callsigns of each entry share the fixed width. As many as fit go side
                // by side, separated by a comma; only the rest wraps onto another line.
                for (var i = 0; i < _board.Rows.Count; i++)
                {
                    var row = _board.Rows[i];
                    if (row == null)
                    {
                        continue;
                    }

                    var perLine = PlanLines(font, row, available);
                    row.Lines = perLine.Length < 1 ? 1 : perLine.Length;
                    row.PerLine = perLine;
                }

                // 2. The width never changes: it is the fixed 220 px.
                if (ClientSize.Width != ClientWidth)
                {
                    Width += ClientWidth - ClientSize.Width;
                }

                // 3. Place the entries: each as tall as the lines it needs.
                var top = PanelPadding;
                for (var i = 0; i < _rowViews.Count; i++)
                {
                    var row = i < _board.Rows.Count ? _board.Rows[i] : null;
                    var lines = row == null || row.Lines < 1 ? 1 : row.Lines;
                    var height = RowView.HeightFor(font, lines);

                    _rowViews[i].SetBounds(
                        PanelPadding,
                        top,
                        Math.Max(40, ClientWidth - PanelPadding * 2),
                        height);

                    top += height + RowGap;
                }

                // The placeholder sits exactly where the entries would be: one line high, no more,
                // and at the panel's top padding so it is not clipped against the header rule.
                if (_placeholder.Visible)
                {
                    _placeholder.SetBounds(
                        PanelPadding,
                        PanelPadding,
                        Math.Max(40, ClientWidth - PanelPadding * 2),
                        rowHeight);
                }

                // The window is exactly as tall as its content: the header plus the entries, or the
                // header plus the single placeholder line when there is nothing to show.
                var wanted2 = HeaderHeight + (_board.Rows.Count == 0
                    ? rowHeight + PanelPadding * 2
                    : top - RowGap + PanelPadding);

                if (ClientSize.Height != wanted2)
                {
                    Height += wanted2 - ClientSize.Height;
                }
            }
            finally
            {
                _rows.ResumeLayout();
                ResumeLayout();
                _suppressResize = false;
            }
        }

        /// <summary>
        /// Works out how the callsigns of one frequency share the fixed width: as many as fit go
        /// side by side on the first line, the rest wrap onto following lines. The advance matches
        /// what <see cref="RowView"/> draws, comma included.
        /// </summary>
        private static int[] PlanLines(Font font, FrequencyBoard.Row row, int available)
        {
            var callsigns = row.Callsigns;
            if (callsigns.Length == 0)
            {
                return new int[0];
            }

            var counts = new List<int>();
            var count = 0;
            var width = 0;

            for (var i = 0; i < callsigns.Length; i++)
            {
                var slot = TextRenderer.MeasureText(callsigns[i], font).Width + 1;
                var comma = i + 1 < callsigns.Length
                    ? TextRenderer.MeasureText(RowView.CallsignSeparator, font).Width + 1
                    : 0;

                // What this callsign adds to the line it lands on. The comma is part of the run,
                // so it counts here exactly as it is drawn.
                var addition = count == 0 ? slot + comma : slot + comma + RowView.CallsignGap;

                if (count > 0 && width + addition > available)
                {
                    // The line is full: start a new one, where the callsign leads without a gap.
                    counts.Add(count);
                    count = 0;
                    width = 0;
                    addition = slot + comma;
                }

                width += addition;
                count++;
            }

            if (count > 0)
            {
                counts.Add(count);
            }

            return counts.ToArray();
        }

        /// <summary>
        /// The window is sized to its content as soon as it is loaded, because the row height can
        /// only be measured once the handle exists and the vatSys font is applied.
        /// </summary>
        protected override void OnLoad(EventArgs eventArgs)
        {
            base.OnLoad(eventArgs);

            LayoutRows();
        }

        /// <summary>
        /// One more layout pass once the window is really on screen: the first one can run before
        /// the docking has settled, which would leave the window too small to see.
        /// </summary>
        protected override void OnShown(EventArgs eventArgs)
        {
            base.OnShown(eventArgs);

            LayoutRows();
        }

        /// <summary>Height of the header line plus its rule.</summary>
        private int HeaderHeight
        {
            get
            {
                var header = _choosed == null ? null : _choosed.Parent;
                var height = header == null ? 17 : header.Height;
                return height + (_separator == null ? 1 : _separator.Height);
            }
        }

        protected override void OnResize(EventArgs eventArgs)
        {
            base.OnResize(eventArgs);

            LayoutRows();
        }

        protected override void OnFormClosed(FormClosedEventArgs eventArgs)
        {
            try
            {
                if (_timer != null)
                {
                    _timer.Stop();
                    _timer.Dispose();
                }

                if (_aboveTimer != null)
                {
                    _aboveTimer.Stop();
                    _aboveTimer.Dispose();
                }

                if (_tooltip != null)
                {
                    _tooltip.Dispose();
                }
            }
            catch
            {
                // ignored
            }

            base.OnFormClosed(eventArgs);
        }
    }
}
