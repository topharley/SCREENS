using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Screens.Instruments
{
    class HightlightInstrument : Instrument
    {
        private const double Tint = 1.0;

        public HightlightInstrument()
        {
            Type = InstrumentType.Hightlight;
            _lineWidth = 12;
        }

        public override Image Draw(Image image)
        {
            HighlightSegment((Bitmap)image, _prevPoint, _newPoint);
            return image;
        }

        public override void MouseMove(Point location)
        {
            if (_mouseDown)
            {
                _newPoint = location;
                _picture.Image = Draw(_sourceImage);
                _prevPoint = location;
            }
        }

        private void HighlightSegment(Bitmap bitmap, Point a, Point b)
        {
            double half = _lineWidth / 2.0;
            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.X, b.X) - half));
            int x1 = Math.Min(bitmap.Width - 1, (int)Math.Ceiling(Math.Max(a.X, b.X) + half));
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, b.Y) - half));
            int y1 = Math.Min(bitmap.Height - 1, (int)Math.Ceiling(Math.Max(a.Y, b.Y) + half));
            if (x1 < x0 || y1 < y0) return;

            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            double radius2 = half * half;

            byte hlB = (byte)Math.Round(255.0 + (_color.B - 255.0) * Tint);
            byte hlG = (byte)Math.Round(255.0 + (_color.G - 255.0) * Tint);
            byte hlR = (byte)Math.Round(255.0 + (_color.R - 255.0) * Tint);

            var rect = new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
            BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int size = Math.Abs(data.Stride) * data.Height;
                byte[] buffer = new byte[size];
                Marshal.Copy(data.Scan0, buffer, 0, size);

                for (int y = 0; y < data.Height; y++)
                {
                    double py = y + rect.Top;
                    int row = y * data.Stride;
                    for (int x = 0; x < data.Width; x++)
                    {
                        double px = x + rect.Left;
                        double t = len2 > 0 ? ((px - a.X) * dx + (py - a.Y) * dy) / len2 : 0;
                        if (t < 0) t = 0;
                        else if (t > 1) t = 1;
                        double ddx = px - (a.X + t * dx);
                        double ddy = py - (a.Y + t * dy);
                        if (ddx * ddx + ddy * ddy > radius2) continue;

                        int i = row + x * 4;
                        if (buffer[i + 3] == 0) continue;
                        if (buffer[i] > hlB) buffer[i] = hlB;
                        if (buffer[i + 1] > hlG) buffer[i + 1] = hlG;
                        if (buffer[i + 2] > hlR) buffer[i + 2] = hlR;
                    }
                }

                Marshal.Copy(buffer, 0, data.Scan0, size);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        internal override void SetWidth(uint lineWidth) { }
    }
}
