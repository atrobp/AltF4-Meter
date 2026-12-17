using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace AltF4
{
    // Theme concepts awaiting approval. 200 x 225 transparent canvas, like src\Shapes.cs.
    // Unlike the character themes, each concept draws its own readout, so call it with the
    // score and the reason line. Art and text use one accent colour that heats with the score
    // (the 'tint' argument is accepted for the app's contract but not needed).
    static class Concepts
    {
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

        static string Value(double score) { return score.ToString("0.##", CultureInfo.InvariantCulture); }

        static string Level(double score)
        {
            if (score < 20) return "CHILL";
            if (score < 40) return "MILDLY ANNOYED";
            if (score < 60) return "TILTING";
            if (score < 80) return "MALDING";
            return "ALT+F4 IMMINENT";
        }

        // Standard centred readout under the art: value, level, reason.
        static void Readout(Graphics g, double score, Color accent, string reason)
        {
            Glow(g, 100, 190, 108, 48, Coal, 165);
            Text(g, Value(score), "Segoe UI Light", 30, Bone, 100, 154, 0.5f, 0.5f);
            Text(g, Level(score), "Bahnschrift", 11, accent, 100, 192, 2.4f, 0.5f);
            Text(g, reason, "Segoe UI", 10, A(215, Bone), 100, 208, 0.2f, 0.5f);
        }

        // ---------------------------------------------------------------- 1. Redline (precision gauge)

        public static void Redline(Graphics g, double score, float heat, Color tint, double time, string reason)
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
            for (int v = 0; v <= 100; v += 20)
            {
                PointF at = Polar(cx, cy, R - 32, start + sweep * v / 100f);
                Text(g, v.ToString(), "Bahnschrift", 9, A(190, v >= 80 ? Color.FromArgb(255, 120, 120) : Bone), at.X, at.Y - 5.5f, 0, 0.5f);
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

            Text(g, Value(score), "Segoe UI Light", 23, Bone, cx, 127, 0.2f, 0.5f);
            Text(g, "STRAIN", "Bahnschrift", 8, A(170, Steel), cx, 156, 3, 0.5f);

            Glow(g, 100, 201, 104, 32, Coal, 175);
            Text(g, Level(score), "Bahnschrift", 11, accent, 100, 189, 2.4f, 0.5f);
            Text(g, reason, "Segoe UI", 10, A(215, Bone), 100, 206, 0.2f, 0.5f);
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

        public static void Vitals(Graphics g, double score, float heat, Color tint, double time, string reason)
        {
            Color accent = Accent(heat);
            float cy = 101;
            // an oval of shade so the trace reads on any wallpaper
            Glow(g, 100, 98, 122, 92, Coal, 250);
            Glow(g, 100, 96, 110, 72, Coal, 190);

            float beats = 1.6f + heat * 3.6f;                 // beats visible across the trace
            float amp = 34 + heat * 22;
            float chaos = Clamp((heat - 0.85f) / 0.15f);
            float scroll = (float)(time * (0.35 + heat * 0.9));

            const int n = 369;
            PointF[] trace = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)(n - 1);
                float x = 8 + u * 184;
                float phase = u * beats + scroll;
                phase -= (float)Math.Floor(phase);
                float v = Beat(phase) * (1 - 0.45f * chaos);
                float s = u * 184 + scroll * 60;
                v += chaos * (float)(0.30 * Math.Sin(s * 0.33) + 0.22 * Math.Sin(s * 0.57 + 1.7) + 0.12 * Math.Sin(s * 1.1));
                v += Clamp((heat - 0.35f) / 0.65f) * 0.05f * (float)(Math.Sin(s * 0.9) * Math.Sin(s * 0.23));
                trace[i] = P(x, cy - v * amp);
            }

            // faint reference graticule, fading towards the edges
            for (int x = 20; x <= 180; x += 16)
                for (int y = 53; y <= 133; y += 16)
                {
                    float d = (float)Math.Sqrt((x - 100) * (x - 100) / 8100.0 + (y - 93) * (y - 93) / 2600.0);
                    Disc(g, A((int)(110 * (1 - d)), Steel), x, y, 0.8f);
                }

            // older signal fades out to the left
            const int parts = 12;
            for (int k = 0; k < parts; k++)
            {
                int from = k * (n - 1) / parts, to = (k + 1) * (n - 1) / parts;
                PointF[] piece = new PointF[to - from + 1];
                Array.Copy(trace, from, piece, 0, piece.Length);
                int strength = 30 + (int)(225 * Math.Pow((k + 1) / (double)parts, 0.8));
                GlowLine(g, accent, 1.7f, strength, piece);
            }
            PointF head = trace[n - 1];
            Glow(g, head.X, head.Y, 14, 14, accent, 190);
            Disc(g, Bone, head.X, head.Y, 2.4f);

            int bpm = (int)(56 + 138 * heat);
            Glow(g, 164, 28, 52, 38, Coal, 140);
            Glow(g, 52, 30, 70, 30, Coal, 120);
            Text(g, "VITALS", "Bahnschrift", 9, A(200, Steel), 16, 20, 3, 0);
            Text(g, bpm.ToString(), "Segoe UI Light", 26, accent, 184, 8, 0, 1);
            Text(g, "BPM", "Bahnschrift", 8, A(200, Steel), 184, 40, 2, 1);
            if (score >= 80 && Math.Sin(time * 7) > -0.6)
            {
                Disc(g, accent, 19, 39, 2.6f);
                Text(g, "ARRHYTHMIA", "Bahnschrift", 8, accent, 26, 34, 1.6f, 0);
            }

            Readout(g, score, accent, reason);
        }

        // ---------------------------------------------------------------- 3. Fracture (obsidian shard)

        static PointF Toward(PointF a, PointF b, float t) { return P(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t); }

        // A jagged path from a to b; only the first 'grown' share of it is returned.
        static PointF[] Crack(PointF a, PointF b, int seed, float grown)
        {
            Random random = new Random(seed);
            const int steps = 9;
            PointF[] full = new PointF[steps + 1];
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            for (int i = 0; i <= steps; i++)
            {
                float off = i == 0 || i == steps ? 0 : (float)(random.NextDouble() - 0.5) * 11;
                full[i] = P(a.X + dx * i / steps - dy / length * off, a.Y + dy * i / steps + dx / length * off);
            }
            float along = Clamp(grown) * steps;
            int whole = (int)along;
            List<PointF> result = new List<PointF>();
            for (int i = 0; i <= whole; i++) result.Add(full[i]);
            if (whole < steps) result.Add(Toward(full[whole], full[whole + 1], along - whole));
            return result.ToArray();
        }

        public static void Fracture(Graphics g, double score, float heat, Color tint, double time, string reason)
        {
            Color accent = Accent(heat);
            PointF[] rim = { P(105, 5), P(137, 40), P(146, 94), P(118, 139), P(93, 150), P(64, 116), P(56, 66), P(75, 29) };
            PointF core = P(95, 69);
            float pulse = (float)(0.8 + 0.2 * Math.Sin(time * (1.5 + heat * 7)));
            float apart = (float)Math.Pow(Clamp((heat - 0.7f) / 0.3f), 1.4) * 11;
            float hover = (float)Math.Sin(time * 1.2) * 2;

            GraphicsState still = g.Save();
            Glow(g, 100, 150, 56, 10, Coal, 190);             // shadow on the "floor"
            g.TranslateTransform(100, 75 + hover);
            g.ScaleTransform(0.87f, 0.87f);
            g.TranslateTransform(-100, -77);
            Glow(g, core.X, core.Y, 92, 86, accent, (int)(Clamp(heat - 0.25f) * 200 * pulse));

            // light held inside, visible once the pieces part
            Glow(g, core.X, core.Y, 40 + apart, 62 + apart, accent, (int)(255 * Clamp((heat - 0.7f) * 5) * pulse));
            Glow(g, core.X, core.Y, 16 + apart, 30 + apart, Bone, (int)(255 * Clamp((heat - 0.8f) * 5) * pulse));

            int n = rim.Length;
            int[] shade = { 76, 46, 24, 17, 22, 34, 58, 98 };    // lit from the upper left
            for (int i = 0; i < n; i++)
            {
                PointF a = rim[i], b = rim[(i + 1) % n];
                float mx = (a.X + b.X + core.X) / 3 - core.X, my = (a.Y + b.Y + core.Y) / 3 - core.Y;
                float len = (float)Math.Sqrt(mx * mx + my * my);
                float push = apart * (0.7f + 0.5f * ((i * 5) % 3) / 2f);
                GraphicsState piece = g.Save();
                g.TranslateTransform(mx / len * push, my / len * push);
                g.TranslateTransform(core.X + mx, core.Y + my);
                g.RotateTransform(apart * 0.55f * (i % 2 == 0 ? 1 : -1));
                g.TranslateTransform(-core.X - mx, -core.Y - my);
                // the facets are cut along the same jagged lines the cracks follow
                PointF[] edgeA = Crack(core, a, 11 + i, 1), edgeB = Crack(core, b, 11 + (i + 1) % n, 1);
                List<PointF> wedge = new List<PointF>(edgeA);
                Array.Reverse(edgeB);
                wedge.AddRange(edgeB);
                GraphicsState whole = g.Save();
                if (apart > 0.5f)
                {
                    using (GraphicsPath clip = new GraphicsPath())
                    {
                        clip.AddPolygon(wedge.ToArray());
                        g.SetClip(clip, CombineMode.Intersect);
                    }
                }

                PointF ridge = Toward(core, Toward(a, b, 0.5f), 0.5f);
                int s = shade[i];
                Color hi = Color.FromArgb(s + 12, s + 17, s + 30), lo = Color.FromArgb(s / 2 + 5, s / 2 + 6, s / 2 + 11);
                Fill(g, hi, lo, 55, core, a, ridge);
                Fill(g, lo, Mix(hi, Coal, 0.25f), 100, ridge, a, b);
                Fill(g, Mix(hi, Coal, 0.5f), lo, 30, core, ridge, b);
                Stroke(g, A(45, Bone), 0.7f, a, ridge, b);
                g.Restore(whole);
                Stroke(g, A(i == 7 || i == 0 || i == 6 ? 210 : 90, Color.FromArgb(178, 190, 212)), 1.1f, a, b);
                if (apart > 0.5f) GlowLine(g, accent, 0.9f, 200, wedge.ToArray());   // hot broken faces
                if (apart > 0.5f) Stroke(g, A(150, Bone), 0.8f, a, b);
                g.Restore(piece);
            }

            // cracks spread from the strike point as the score climbs
            if (apart <= 0.5f)
            {
                int[] order = { 1, 5, 3, 7, 0, 4, 2, 6 };
                for (int k = 0; k < n; k++)
                {
                    float grown = (float)(score - 6 - k * 8) / 20f;
                    if (grown <= 0) continue;
                    PointF[] path = Crack(core, rim[order[k]], 11 + order[k], grown);
                    Stroke(g, A(170, Coal), 3, path);
                    GlowLine(g, accent, 1.1f, 235, path);
                    if (grown > 0.6f)
                    {
                        PointF branch = Toward(path[4], rim[(order[k] + 1) % n], 0.55f);
                        GlowLine(g, accent, 0.7f, 190, Crack(path[4], branch, 40 + k, (grown - 0.6f) * 2));
                    }
                }
                Glow(g, core.X, core.Y, 9 + heat * 14, 9 + heat * 14, accent, (int)(40 + heat * 190));
            }

            // splinters thrown clear
            if (score >= 82)
            {
                Random random = new Random(7);
                float far = (heat - 0.82f) / 0.18f;
                for (int i = 0; i < 16; i++)
                {
                    double angle = random.NextDouble() * Math.PI * 2;
                    float age = (float)((time * 0.25 + random.NextDouble()) % 1.0);
                    float d = 48 + age * 28 + far * 8;
                    float x = core.X + (float)Math.Cos(angle) * d, y = core.Y + (float)Math.Sin(angle) * d * 0.95f;
                    float s = 1.5f + (float)random.NextDouble() * 4 * far;
                    double turn = time * 2 + i;
                    PointF[] bit = {
                        P(x + (float)Math.Cos(turn) * s * 1.7f, y + (float)Math.Sin(turn) * s * 1.7f),
                        P(x + (float)Math.Cos(turn + 2.3) * s, y + (float)Math.Sin(turn + 2.3) * s),
                        P(x + (float)Math.Cos(turn + 4) * s * 0.7f, y + (float)Math.Sin(turn + 4) * s * 0.7f) };
                    using (Brush b = new SolidBrush(A((int)(255 * (1 - age * 0.7f)), Graphite))) g.FillPolygon(b, bit);
                    Stroke(g, A((int)(230 * (1 - age)), accent), 0.9f, bit[0], bit[1], bit[2]);
                }
            }
            g.Restore(still);

            Readout(g, score, accent, reason);
        }

        // ---------------------------------------------------------------- 4. Arc Gap (high voltage)

        // Midpoint-displaced lightning between two points.
        static PointF[] Bolt(PointF a, PointF b, float spread, Random random)
        {
            List<PointF> points = new List<PointF> { a, b };
            for (int level = 0; level < 5; level++)
            {
                for (int i = points.Count - 1; i > 0; i--)
                {
                    PointF from = points[i - 1], to = points[i];
                    float off = (float)(random.NextDouble() - 0.5) * spread;
                    float dx = to.X - from.X, dy = to.Y - from.Y;
                    float len = (float)Math.Sqrt(dx * dx + dy * dy) + 0.001f;
                    points.Insert(i, P((from.X + to.X) / 2 - dy / len * off, (from.Y + to.Y) / 2 + dx / len * off));
                }
                spread *= 0.52f;
            }
            return points.ToArray();
        }

        // Upper electrode: cap, ribbed insulator, collar, tapered tungsten tip ending at y = 46.
        static void Electrode(Graphics g, float heat, Color accent)
        {
            Color bright = Color.FromArgb(196, 202, 214), dim = Color.FromArgb(38, 41, 50);
            Metal(g, 84, 4, 32, 9, bright, dim);
            Metal(g, 95, 13, 10, 20, bright, dim);
            for (int i = 0; i < 3; i++)
            {
                float w = 44 - i * 6, y = 14 + i * 6.5f;
                Metal(g, 100 - w / 2, y, w, 3.6f, Color.FromArgb(104, 110, 126), Color.FromArgb(22, 24, 30));
            }
            Metal(g, 89, 33, 22, 6, bright, dim);
            PointF[] tip = { P(92, 39), P(108, 39), P(101.5f, 52), P(98.5f, 52) };
            Fill(g, Mix(dim, accent, Clamp(heat - 0.35f) * 1.4f), Mix(Steel, Bone, heat), 90, tip);
            Stroke(g, A(120, Bone), 0.8f, tip[0], tip[3]);
        }

        // A cylinder seen side on.
        static void Metal(Graphics g, float x, float y, float w, float h, Color light, Color dark)
        {
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(x - 1, y, w + 2, h), dark, dark, 0f))
            {
                ColorBlend blend = new ColorBlend(4);
                blend.Colors = new Color[] { dark, light, Mix(light, dark, 0.65f), dark };
                blend.Positions = new float[] { 0, 0.3f, 0.65f, 1 };
                b.InterpolationColors = blend;
                g.FillRectangle(b, x, y, w, h);
            }
            using (Pen edge = new Pen(A(200, Coal), 0.8f)) g.DrawRectangle(edge, x, y, w, h);
        }

        public static void ArcGap(Graphics g, double score, float heat, Color tint, double time, string reason)
        {
            Color accent = Accent(heat);
            PointF top = P(100, 52), bottom = P(100, 100);
            Random random = new Random((int)(time * 14) * 31 + 5);

            Glow(g, 100, 76, 60, 66, Coal, 170);
            Glow(g, 100, 76, 36 + heat * 40, 42 + heat * 28, accent, (int)(25 + 100 * heat * heat));

            // support yoke
            using (Pen back = new Pen(A(230, Coal), 6)) g.DrawArc(back, 38, 8, 124, 136, 112, 136);
            using (Pen yoke = new Pen(Color.FromArgb(92, 98, 114), 3)) g.DrawArc(yoke, 38, 8, 124, 136, 112, 136);
            Stroke(g, Color.FromArgb(92, 98, 114), 3, P(77, 9), P(86, 9));
            Stroke(g, Color.FromArgb(92, 98, 114), 3, P(77, 143), P(86, 143));
            using (Pen back = new Pen(A(230, Coal), 6)) g.DrawArc(back, 38, 8, 124, 136, -68, 136);
            using (Pen yoke = new Pen(Color.FromArgb(92, 98, 114), 3)) g.DrawArc(yoke, 38, 8, 124, 136, -68, 136);
            Stroke(g, Color.FromArgb(92, 98, 114), 3, P(114, 9), P(123, 9));
            Stroke(g, Color.FromArgb(92, 98, 114), 3, P(114, 143), P(123, 143));
            // level marks along the yoke
            for (int i = 0; i <= 20; i++)
            {
                float angle = 132 + 96 * i / 20f;
                double a = angle * Math.PI / 180;
                float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                bool on = i * 5 <= score;
                Stroke(g, on ? accent : A(130, Steel), on ? 1.8f : 1,
                    P(100 + c * 67, 76 + s * 73), P(100 + c * (i % 5 == 0 ? 76 : 72), 76 + s * (i % 5 == 0 ? 82 : 78)));
            }

            Electrode(g, heat, accent);
            GraphicsState flip = g.Save();
            g.TranslateTransform(0, 152);
            g.ScaleTransform(1, -1);
            Electrode(g, heat, accent);
            g.Restore(flip);

            // corona, then a single thread, then a full breakdown
            float corona = 5 + heat * 10;
            foreach (PointF end in new PointF[] { top, bottom })
            {
                Glow(g, end.X, end.Y, corona, corona, accent, (int)(70 + 130 * heat));
                Disc(g, A(230, Bone), end.X, end.Y, 1 + heat * 2.6f);
            }
            if (score < 25)
            {
                for (int i = 0; i < 3; i++)
                {
                    float y = 60 + (float)((time * 9 + i * 13) % 32);
                    Disc(g, A(150, accent), 100 + (float)Math.Sin(time * 2 + i * 2) * 4, y, 1);
                }
                GlowLine(g, accent, 0.6f, 120, Bolt(top, P(96, 67), 7, random));
                GlowLine(g, accent, 0.6f, 120, Bolt(bottom, P(104, 87), 7, random));
            }
            else
            {
                int bolts = 1 + (int)Math.Max(0, (score - 45) / 17);
                for (int i = 0; i < bolts; i++)
                {
                    PointF[] bolt = Bolt(top, bottom, i == 0 ? 8 + heat * 22 : 28 + heat * 40, random);
                    GlowLine(g, accent, i == 0 ? 0.8f + heat * 1.8f : 0.8f, i == 0 ? 255 : 130, bolt);
                    if (i == 0 && score >= 60) Stroke(g, Bone, 0.6f + heat * 1.6f, bolt);
                }
            }
            if (score >= 75)
            {
                // leaders jumping to the yoke
                int count = 1 + (int)((score - 75) / 6);
                for (int i = 0; i < count; i++)
                {
                    bool left = i % 2 == 0;
                    PointF from = i < 2 ? top : bottom;
                    double a = (left ? 150 + random.NextDouble() * 60 : -30 + random.NextDouble() * 60) * Math.PI / 180;
                    float reachX = left ? 62 : 56, reachY = 66;
                    PointF to = P(100 + (float)Math.Cos(a) * reachX, 76 + (float)Math.Sin(a) * reachY);
                    GlowLine(g, accent, 0.7f, 220, Bolt(from, to, 26, random));
                    Glow(g, to.X, to.Y, 8, 8, accent, 200);
                }
            }

            Text(g, ((int)Math.Round(12 + 488 * heat)).ToString() + " kV", "Bahnschrift", 9, A(230, Bone), 196, 138, 1, 1);
            Readout(g, score, accent, reason);
        }

        // ---------------------------------------------------------------- 5. Event Horizon

        public static void EventHorizon(Graphics g, double score, float heat, Color tint, double time, string reason)
        {
            Color accent = Accent(heat);
            float cx = 100, cy = 78;
            float hole = 17 + heat * 17;
            float speed = 0.35f + heat * heat * 3.2f;

            Glow(g, cx, cy, 96, 80, accent, (int)(35 + 110 * heat));
            Glow(g, cx, cy, hole * 2.4f, hole * 2.4f, Coal, 235);

            GraphicsState still = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(-13 - (score >= 85 ? (float)Math.Sin(time * 23) * (heat - 0.85f) * 14 : 0));

            // polar jets
            if (score >= 60)
            {
                float length = 34 + 42 * (heat - 0.6f) / 0.4f;
                foreach (int side in new int[] { -1, 1 })
                {
                    float flicker = 1 + 0.08f * (float)Math.Sin(time * 19 + side);
                    Glow(g, 0, side * length * 0.5f, 5 + heat * 9, length * 0.8f * flicker, accent, (int)(255 * Clamp((heat - 0.55f) * 3)));
                    GlowLine(g, Mix(accent, Bone, 0.55f), 1.2f, 210, P(0, side * hole * 0.8f), P(0, side * length * flicker));
                }
            }

            Disk(g, heat, accent, time, speed, hole, false);

            // the hole and its lensed light
            Glow(g, 0, 0, hole * 1.55f, hole * 1.55f, accent, (int)(150 + 100 * heat));
            Disc(g, Color.FromArgb(3, 3, 6), 0, 0, hole);
            Arc(g, A(70, accent), 8, 0, 0, hole + 2, 0, 360);
            Arc(g, Mix(accent, Bone, 0.6f), 1.3f, 0, 0, hole + 0.8f, 0, 360);
            Arc(g, A(200, accent), 3 + heat * 2, 0, 0, hole + 6, 188, 164);
            Arc(g, A(90, accent), 1.2f, 0, 0, hole + 11, 200, 140);

            Disk(g, heat, accent, time, speed, hole, true);
            g.Restore(still);

            // shock rings when it is about to go
            if (score >= 90)
            {
                for (int i = 0; i < 2; i++)
                {
                    float age = (float)((time * 0.7 + i * 0.5) % 1.0);
                    Arc(g, A((int)(170 * (1 - age)), accent), 1.2f, cx, cy, hole + 8 + age * 44, 0, 360);
                }
            }

            Readout(g, score, accent, reason);
        }

        // Orbiting streaks; drawn in two halves so the far side passes behind the hole.
        static void Disk(Graphics g, float heat, Color accent, double time, float speed, float hole, bool front)
        {
            Random random = new Random(21);
            int count = 150 + (int)(heat * 190);
            for (int i = 0; i < count; i++)
            {
                float depth = (float)Math.Pow(random.NextDouble(), 1.5);       // denser inside
                float rx = hole + 7 + depth * (80 - hole + heat * 6);
                float ry = rx * 0.27f;
                float orbit = (float)(random.NextDouble() * 360 + time * speed * 2600 / rx) % 360;
                float length = 6 + (float)random.NextDouble() * 22 + heat * 26;
                float wobble = heat > 0.8f ? (float)Math.Sin(time * 17 + i) * (heat - 0.8f) * 12 : 0;

                // angle 0..180 is the near side
                if ((((orbit + length / 2) % 360) < 180) != front) continue;
                Color c = Mix(Mix(Bone, accent, 0.35f + depth * 1.6f), Coal, Math.Max(0, depth - 0.65f));
                int alpha = (int)((235 - depth * 170) * (0.55f + random.NextDouble() * 0.45));
                using (Pen p = new Pen(A(alpha, c), 0.7f + (1 - depth) * 1.3f))
                    g.DrawArc(p, -rx, -ry + wobble, rx * 2, ry * 2, orbit, length);
            }
        }
    }
}
