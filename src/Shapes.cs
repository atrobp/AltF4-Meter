using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace AltF4
{
    // Free-floating themes, drawn on a 200 x 225 transparent canvas.
    enum Shape { Box, Redline, Vitals }

    static class Art
    {
        public static void Draw(Graphics g, Shape shape, double score, double peak, double time, string title, string reason)
        {
            float heat = (float)(score / 100);
            if (shape == Shape.Redline) Redline(g, score, heat, time, title, reason, peak);
            else Vitals(g, score, heat, time, title, reason);
        }
        static readonly Color Coal = Color.FromArgb(14, 15, 19);
        static readonly Color Graphite = Color.FromArgb(34, 37, 44);
        static readonly Color Steel = Color.FromArgb(128, 136, 150);
        static readonly Color Bone = Color.FromArgb(232, 234, 238);

        // ---------------------------------------------------------------- shared helpers

        static float Clamp(float v) { return Math.Max(0, Math.Min(1, v)); }

        static Color Mix(Color a, Color b, float t)
        {
            t = Clamp(t);
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        static Color A(int alpha, Color c) { return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c); }

        // ice blue -> sand -> amber -> signal red
        static Color Accent(float heat)
        {
            if (heat < 0.4f) return Mix(Color.FromArgb(126, 184, 206), Color.FromArgb(206, 190, 148), heat / 0.4f);
            if (heat < 0.7f) return Mix(Color.FromArgb(206, 190, 148), Color.FromArgb(255, 146, 52), (heat - 0.4f) / 0.3f);
            return Mix(Color.FromArgb(255, 146, 52), Color.FromArgb(255, 48, 56), (heat - 0.7f) / 0.25f);
        }

        static PointF P(float x, float y) { return new PointF(x, y); }

        static PointF Polar(float cx, float cy, float r, double degrees)
        {
            double a = degrees * Math.PI / 180;
            return P(cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r);
        }

        static Pen Line(Color c, float width)
        {
            return new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }

        static void Stroke(Graphics g, Color c, float width, params PointF[] points)
        {
            using (Pen p = Line(c, width)) g.DrawLines(p, points);
        }

        static void Arc(Graphics g, Color c, float width, float cx, float cy, float r, float start, float sweep)
        {
            if (Math.Abs(sweep) < 0.1f) return;
            using (Pen p = new Pen(c, width)) g.DrawArc(p, cx - r, cy - r, r * 2, r * 2, start, sweep);
        }

        // A polyline with a soft halo around a bright thin core.
        static void GlowLine(Graphics g, Color c, float width, int strength, params PointF[] points)
        {
            Stroke(g, A(strength / 9, c), width * 6, points);
            Stroke(g, A(strength / 4, c), width * 3, points);
            Stroke(g, A(strength, c), width, points);
        }

        // Radial light that fades to nothing.
        static void Glow(Graphics g, float cx, float cy, float rx, float ry, Color c, int alpha)
        {
            if (alpha <= 0 || rx <= 0 || ry <= 0) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
                using (PathGradientBrush b = new PathGradientBrush(path))
                {
                    b.CenterColor = A(alpha, c);
                    b.SurroundColors = new Color[] { A(0, c) };
                    Blend blend = new Blend();
                    blend.Positions = new float[] { 0, 0.3f, 0.65f, 1 };
                    blend.Factors = new float[] { 0, 0.12f, 0.55f, 1 };
                    b.Blend = blend;
                    g.FillPath(b, path);
                }
            }
        }

        static void Disc(Graphics g, Color c, float cx, float cy, float r)
        {
            using (Brush b = new SolidBrush(c)) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
        }

        static void Fill(Graphics g, Color from, Color to, float angle, params PointF[] points)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(points);
                RectangleF r = path.GetBounds();
                r.Inflate(1, 1);
                using (LinearGradientBrush b = new LinearGradientBrush(r, from, to, angle)) g.FillPath(b, path);
            }
        }

        static FontFamily Family(string name)
        {
            try { return new FontFamily(name); }
            catch (ArgumentException) { return new FontFamily("Segoe UI"); }
        }

        // Letter-spaced text with a soft shadow. align: 0 left, 0.5 centre, 1 right.
        static void Text(Graphics g, string text, string font, float size, Color color, float x, float y, float tracking, float align)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (text.Length > 36) text = text.Substring(0, 34) + "...";
            using (FontFamily family = Family(font))
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            using (Font measure = new Font(family, size, FontStyle.Regular, GraphicsUnit.Pixel))
            using (GraphicsPath path = new GraphicsPath())
            {
                format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                float[] widths = new float[text.Length];
                float total = -tracking;
                for (int i = 0; i < text.Length; i++)
                {
                    widths[i] = g.MeasureString(text[i].ToString(), measure, PointF.Empty, format).Width;
                    total += widths[i] + tracking;
                }
                float at = x - total * align;
                for (int i = 0; i < text.Length; i++)
                {
                    path.AddString(text[i].ToString(), family, 0, size, P(at, y), format);
                    at += widths[i] + tracking;
                }
                using (Pen soft = Line(A(45, Coal), 5)) g.DrawPath(soft, path);
                using (Pen near = Line(A(120, Coal), 2.2f)) g.DrawPath(near, path);
                using (Brush b = new SolidBrush(color)) g.FillPath(b, path);
            }
        }

        static string Value(double score) { return Meter.Format(score).TrimEnd('%'); }

        // Crisp dark nameplate for the level and reason, readable on any wallpaper.
        static void Plate(Graphics g, Color accent, string title, string reason, float y)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                float x = 22, w = 156, h = 34;
                path.AddArc(x, y, h, h, 90, 180);
                path.AddArc(x + w - h, y, h, h, 270, 180);
                path.CloseFigure();
                using (Brush back = new SolidBrush(A(232, Coal))) g.FillPath(back, path);
                using (Pen edge = new Pen(A(110, accent), 1)) g.DrawPath(edge, path);
            }
            Text(g, title, "Bahnschrift", 11, accent, 100, y + 5, 2.2f, 0.5f);
            Text(g, reason.Length > 28 ? reason.Substring(0, 26) + "..." : reason, "Segoe UI", 9.5f, A(215, Bone), 100, y + 19, 0.2f, 0.5f);
        }
        // ---------------------------------------------------------------- 1. Redline (precision gauge)

        static void Redline(Graphics g, double score, float heat, double time, string title, string reason, double peak)
        {
            Color accent = Accent(heat);
            float cx = 100, cy = 93, R = 84;
            float alarm = score >= 80 ? (float)(0.65 + 0.35 * Math.Sin(time * (4 + heat * 6))) : 0;

            Glow(g, cx, cy, R + 14, R + 14, accent, (int)(40 + 190 * alarm * Clamp((heat - 0.75f) * 4)));
            // bezel and face
            using (LinearGradientBrush bezel = new LinearGradientBrush(new RectangleF(cx - R - 1, cy - R - 1, R * 2 + 2, R * 2 + 2),
                Color.FromArgb(176, 182, 194), Color.FromArgb(32, 34, 40), 60f))
                g.FillEllipse(bezel, cx - R, cy - R, R * 2, R * 2);
            Disc(g, Coal, cx, cy, R - 3.5f);
            Glow(g, cx, cy - 30, 66, 54, Color.FromArgb(108, 118, 140), 70);
            Arc(g, A(110, Bone), 0.8f, cx, cy, R - 6.5f, 0, 360);

            // scale: 270 degrees from lower left to lower right
            float start = 135, sweep = 270;
            Arc(g, A(120, Color.FromArgb(255, 48, 56)), 4, cx, cy, R - 11, start + sweep * 0.8f, sweep * 0.2f);
            for (int i = 0; i <= 50; i++)
            {
                float angle = start + sweep * i / 50;
                bool major = i % 5 == 0;
                Color c = i >= 40 ? Color.FromArgb(255, 92, 92) : Bone;
                bool passed = i * 2 <= score;
                Stroke(g, A(passed ? 255 : 90, c), major ? 1.7f : 0.8f,
                    Polar(cx, cy, R - 14, angle), Polar(cx, cy, R - (major ? 23 : 19), angle));
            }
            // travelled arc
            float reach = sweep * heat;
            Arc(g, A(45, accent), 9, cx, cy, R - 11, start, reach);
            Arc(g, accent, 2.4f, cx, cy, R - 11, start, reach);

            // needle, trembling near the limit
            float jitter = score >= 70 ? (float)(Math.Sin(time * 41) * Math.Sin(time * 17 + 1)) * (heat - 0.7f) * 9 : 0;
            float a = start + reach + jitter;
            PointF tip = Polar(cx, cy, R - 16, a), tail = Polar(cx, cy, 20, a + 180);
            Stroke(g, A(60, accent), 6, Polar(cx, cy, 30, a), tip);
            using (Brush b = new SolidBrush(accent))
                g.FillPolygon(b, new PointF[] { Polar(cx, cy, 3, a - 90), tip, Polar(cx, cy, 3, a + 90) });
            Stroke(g, Steel, 2.6f, tail, P(cx, cy));
            Disc(g, Color.FromArgb(166, 172, 184), cx, cy, 7);
            Disc(g, Graphite, cx, cy, 5);
            Disc(g, accent, cx, cy, 1.8f);

            // numerals go on top so the needle never hides them
            for (int v = 0; v <= 100; v += 20)
            {
                PointF at = Polar(cx, cy, R - 32, start + sweep * v / 100f);
                Text(g, v.ToString(), "Bahnschrift", 9, A(190, v >= 80 ? Color.FromArgb(255, 120, 120) : Bone), at.X, at.Y - 5.5f, 0, 0.5f);
            }

            // highest point reached so far
            if (peak > 1)
            {
                float mark = start + sweep * (float)Math.Min(100, peak) / 100;
                using (Brush b = new SolidBrush(Bone))
                    g.FillPolygon(b, new PointF[] { Polar(cx, cy, R - 9, mark), Polar(cx, cy, R - 1, mark - 3), Polar(cx, cy, R - 1, mark + 3) });
            }

            Text(g, Value(score), "Segoe UI Light", 23, Bone, cx, 127, 0.2f, 0.5f);
            Text(g, "STRAIN", "Bahnschrift", 8, A(170, Steel), cx, 156, 3, 0.5f);

            Plate(g, accent, title, reason, 184);
        }

        // ---------------------------------------------------------------- 2. Vitals (ECG trace)

        static float Bump(float x, float centre, float width)
        {
            float d = (x - centre) / width;
            return (float)Math.Exp(-d * d);
        }

        // One heartbeat over phase 0..1, upwards positive.
        static float Beat(float p)
        {
            return 0.13f * Bump(p, 0.2f, 0.045f) - 0.16f * Bump(p, 0.36f, 0.016f) + Bump(p, 0.40f, 0.019f)
                - 0.34f * Bump(p, 0.445f, 0.018f) + 0.25f * Bump(p, 0.66f, 0.065f);
        }

        static void Vitals(Graphics g, double score, float heat, double time, string title, string reason)
        {
            Color accent = Accent(heat);
            float cy = 101;
            float beats = 1.6f + heat * 3.6f;                 // beats visible across the trace
            float amp = 30 + heat * 18;
            float chaos = Clamp((heat - 0.85f) / 0.15f);
            float scroll = (float)(time * (0.35 + heat * 0.9));

            const int n = 369;
            PointF[] trace = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)(n - 1);
                float x = 13 + u * 172;
                float phase = u * beats + scroll;
                phase -= (float)Math.Floor(phase);
                float v = Beat(phase) * (1 - 0.45f * chaos);
                float s = u * 184 + scroll * 60;
                v += chaos * (float)(0.30 * Math.Sin(s * 0.33) + 0.22 * Math.Sin(s * 0.57 + 1.7) + 0.12 * Math.Sin(s * 1.1));
                v += Clamp((heat - 0.35f) / 0.65f) * 0.05f * (float)(Math.Sin(s * 0.9) * Math.Sin(s * 0.23));
                trace[i] = P(x, cy - v * amp);
            }

            // older signal fades out to the left
            const int parts = 12;
            for (int k = 0; k < parts; k++)
            {
                int from = k * (n - 1) / parts, to = (k + 1) * (n - 1) / parts;
                PointF[] piece = new PointF[to - from + 1];
                Array.Copy(trace, from, piece, 0, piece.Length);
                int strength = 30 + (int)(225 * Math.Pow((k + 1) / (double)parts, 0.8));
                Stroke(g, A(strength * 3 / 4, Coal), 4, piece);
                GlowLine(g, accent, 1.7f, strength, piece);
            }
            PointF head = trace[n - 1];
            Glow(g, head.X, head.Y, 14, 14, accent, 190);
            Disc(g, Bone, head.X, head.Y, 2.4f);

            int bpm = (int)(56 + 138 * heat);
            Text(g, "VITALS", "Bahnschrift", 9, A(220, Steel), 100, 17, 3, 0.5f);
            Text(g, bpm.ToString() + " BPM", "Bahnschrift", 11, accent, 100, 31, 1.5f, 0.5f);
            // lamp that kicks on every beat
            float lead = beats + scroll;
            float kick = Bump(lead - (float)Math.Floor(lead), 0.45f, 0.12f);
            Glow(g, 57, 37, 5 + kick * 7, 5 + kick * 7, accent, (int)(80 + 170 * kick));
            Disc(g, accent, 57, 37, 2 + kick);
            if (score >= 80 && Math.Sin(time * 7) > -0.6)
                Text(g, "ARRHYTHMIA", "Bahnschrift", 8, accent, 100, 47, 1.6f, 0.5f);

            Text(g, Value(score), "Segoe UI Light", 30, Bone, 100, 136, 0.5f, 0.5f);
            Plate(g, accent, title, reason, 184);
        }    }
}
