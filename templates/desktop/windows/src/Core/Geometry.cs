using System;
using System.Collections.Generic;

namespace Telic
{
    public struct Rect
    {
        public double X, Y, W, H;
        public Rect(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; }
        public double MidX { get { return X + W / 2; } }
        public double MidY { get { return Y + H / 2; } }
        public bool Contains(double px, double py) { return px >= X && px < X + W && py >= Y && py < Y + H; }
        public bool Intersect(Rect o, out Rect r)
        {
            double x0 = Math.Max(X, o.X), y0 = Math.Max(Y, o.Y), x1 = Math.Min(X + W, o.X + o.W), y1 = Math.Min(Y + H, o.Y + o.H);
            if (x1 > x0 && y1 > y0) { r = new Rect(x0, y0, x1 - x0, y1 - y0); return true; }
            r = new Rect(); return false;
        }
        public override string ToString() { return "(" + X + "," + Y + " " + W + "x" + H + ")"; }
    }

    /// <summary>
    /// One monitor. Frame is in physical pixels on the virtual desktop (what UI Automation and Win32 give for a
    /// per-monitor DPI aware process). Scale is the DPI scale (1.0 at 100 percent, 1.5 at 150 percent).
    /// </summary>
    public class Display
    {
        public int Index;
        public Rect Frame;
        public double Scale;
        public Display(int index, Rect framePx, double scale) { Index = index; Frame = framePx; Scale = scale; }
        /// <summary>The monitor's top left in global points: pixels divided by the scale.</summary>
        public double OriginX { get { return Frame.X / Scale; } }
        public double OriginY { get { return Frame.Y / Scale; } }
    }

    public class Box
    {
        public double X, Y, W, H, ViewW, ViewH;
        public Dictionary<string, object> ToObj()
        {
            return Json.Dict("x", X, "y", Y, "w", W, "h", H, "unit", "surface-px", "viewport", Json.Dict("w", ViewW, "h", ViewH));
        }
    }

    public static class Place
    {
        /// <summary>The monitor that holds the middle of the rect (pixels). If none does, the one with the most overlap, else the nearest.</summary>
        public static Display DisplayFor(Rect px, IList<Display> ds)
        {
            if (ds.Count == 0) return null;
            foreach (var d in ds) if (d.Frame.Contains(px.MidX, px.MidY)) return d;
            Display best = null; double bestArea = 0;
            foreach (var d in ds)
            {
                Rect r;
                if (px.Intersect(d.Frame, out r) && r.W * r.H > bestArea) { bestArea = r.W * r.H; best = d; }
            }
            if (best != null) return best;
            Display near = ds[0]; double nd = double.MaxValue;
            foreach (var d in ds)
            {
                double dx = Math.Max(Math.Max(d.Frame.X - px.MidX, 0), px.MidX - (d.Frame.X + d.Frame.W));
                double dy = Math.Max(Math.Max(d.Frame.Y - px.MidY, 0), px.MidY - (d.Frame.Y + d.Frame.H));
                double dist = dx * dx + dy * dy;
                if (dist < nd) { nd = dist; near = d; }
            }
            return near;
        }

        static double R2(double v) { return Math.Round(v, 2); }

        /// <summary>
        /// Rule R4: the box in points, local to the monitor (origin at the monitor's top left), cut to the monitor,
        /// with the monitor size in points as the viewport.
        /// </summary>
        public static Box LocalBox(Rect px, Display d)
        {
            double vw = R2(d.Frame.W / d.Scale), vh = R2(d.Frame.H / d.Scale);
            Func<double, double, double> clamp = (v, hi) => Math.Min(Math.Max(v, 0), hi);
            double x0 = clamp(R2((px.X - d.Frame.X) / d.Scale), vw), y0 = clamp(R2((px.Y - d.Frame.Y) / d.Scale), vh);
            double x1 = clamp(R2((px.X + px.W - d.Frame.X) / d.Scale), vw), y1 = clamp(R2((px.Y + px.H - d.Frame.Y) / d.Scale), vh);
            return new Box { X = x0, Y = y0, W = R2(x1 - x0), H = R2(y1 - y0), ViewW = vw, ViewH = vh };
        }

        /// <summary>A stored box and its monitor (origin in points, scale) back to a rect in physical pixels.</summary>
        public static Rect PixelRect(double x, double y, double w, double h, double originX, double originY, double scale)
        {
            return new Rect((originX + x) * scale, (originY + y) * scale, w * scale, h * scale);
        }
    }
}
