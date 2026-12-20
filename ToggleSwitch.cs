using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.ComponentModel;
namespace spotifyAutoPause
{
    /// <summary>An iOS-style on/off switch with a sliding animation.</summary>
    public class ToggleSwitch : Control
    {
        private const int DurationMs = 160;

        private bool _checked;
        private float _progress;            // 0 = fully off, 1 = fully on
        private float _from, _to;
        private readonly Stopwatch _clock = new();
        private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };

        public event EventHandler? CheckedChanged;
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color OnColor { get; set; } = Color.FromArgb(29, 185, 84);    // Spotify green

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color OffColor { get; set; } = Color.FromArgb(75, 75, 75);

        /// <summary>Color painted behind the switch (match the card it sits on).</summary>
        /// 
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color BackdropColor { get; set; } = Color.FromArgb(30, 30, 30);
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked == value) return;
                _checked = value;

                // Animate only when visible; otherwise (e.g. initial load) jump straight to the state
                if (IsHandleCreated && Visible)
                {
                    _from = _progress;
                    _to = _checked ? 1f : 0f;
                    _clock.Restart();
                    _anim.Start();
                }
                else
                {
                    _progress = _checked ? 1f : 0f;
                    Invalidate();
                }

                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);   // don't steal focus
            Size = new Size(46, 24);
            Cursor = Cursors.Hand;

            _anim.Tick += (_, _) =>
            {
                float t = Math.Min(1f, _clock.ElapsedMilliseconds / (float)DurationMs);
                float eased = 1f - (float)Math.Pow(1f - t, 3);   // ease-out
                _progress = _from + (_to - _from) * eased;
                Invalidate();

                if (t >= 1f)
                {
                    _progress = _to;
                    _anim.Stop();
                }
            };
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Checked = !Checked;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _anim.Dispose();
            base.Dispose(disposing);
        }

        private static Color Lerp(Color a, Color b, float t) => Color.FromArgb(
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackdropColor);

            int h = Height - 1;
            int w = Width - 1;

            using var track = new GraphicsPath();
            track.AddArc(0, 0, h, h, 90, 180);
            track.AddArc(w - h, 0, h, h, 270, 180);
            track.CloseFigure();

            using (var brush = new SolidBrush(Lerp(OffColor, OnColor, _progress)))
                g.FillPath(brush, track);

            int pad = 3;
            int d = h - pad * 2;
            float xOff = pad;
            float xOn = w - pad - d;
            float x = xOff + (xOn - xOff) * _progress;
            g.FillEllipse(Brushes.White, x, pad, d, d);
        }
    }
}