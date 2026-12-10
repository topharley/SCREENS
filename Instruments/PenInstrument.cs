using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Screens.Instruments
{
    class PenInstrument : Instrument
    {
        private const float Tension = 0.25f;
        private readonly List<Point> _points = new List<Point>();

        public PenInstrument()
        {
            Type = InstrumentType.Pen;
        }

        public override void MouseDown(MouseEventArgs e)
        {
            base.MouseDown(e);
            _points.Clear();
            _points.Add(e.Location);
        }

        public override void MouseUp(Image image)
        {
            base.MouseUp(image);
            _points.Clear();
        }

        public override void MouseMove(Point location)
        {
            if (_mouseDown)
            {
                _points.Add(location);
                _picture.Image = Draw((Image)_sourceImage.Clone());
            }
        }

        public override Image Draw(Image image)
        {
            if (_points.Count == 0) return image;
            using (Graphics graphics = Graphics.FromImage(image))
            using (Pen pen = new Pen(_color, _lineWidth))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                if (_points.Count == 1)
                {
                    graphics.FillEllipse(pen.Brush,
                        _points[0].X - pen.Width / 2.0f,
                        _points[0].Y - pen.Width / 2.0f,
                        pen.Width, pen.Width);
                    return image;
                }

                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddCurve(_points.ToArray(), Tension);
                    graphics.DrawPath(pen, path);
                }
            }
            return image;
        }
    }
}
