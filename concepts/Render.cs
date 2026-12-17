using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace AltF4
{
    // Draws every concept at four scores into one preview sheet.
    // Build and run from this folder:
    //   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /r:System.Drawing.dll /out:render.exe Concepts.cs Render.cs
    //   render.exe preview.png [time-in-seconds]
    static class Render
    {
        delegate void Concept(Graphics g, double score, float heat, Color tint, double time, string reason);

        static void Main(string[] args)
        {
            string path = args.Length > 0 ? args[0] : "preview.png";
            double time = args.Length > 1 ? double.Parse(args[1], CultureInfo.InvariantCulture) : 1.3;

            string[] names = { "1.  Redline", "2.  Vitals", "3.  Fracture", "4.  Arc Gap", "5.  Event Horizon" };
            Concept[] concepts = { Concepts.Redline, Concepts.Vitals, Concepts.Fracture, Concepts.ArcGap, Concepts.EventHorizon };
            double[] scores = { 8, 50, 75, 99.42 };
            string[] reasons = { "all calm", "build failed", "server error", "connection lost" };

            const int cellW = 224, cellH = 232, header = 30;
            using (Bitmap sheet = new Bitmap(cellW * 4, (cellH + header) * concepts.Length, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(sheet))
            using (Font title = new Font("Segoe UI Semibold", 17, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Pen divider = new Pen(Color.FromArgb(70, 255, 255, 255), 1))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.FromArgb(96, 108, 122));
                for (int row = 0; row < concepts.Length; row++)
                {
                    int top = row * (cellH + header);
                    if (row > 0) g.DrawLine(divider, 0, top, sheet.Width, top);
                    g.DrawString(names[row], title, Brushes.White, 10, top + 5);
                    for (int i = 0; i < 4; i++)
                    {
                        GraphicsState still = g.Save();
                        g.TranslateTransform(i * cellW + 12, top + header);
                        concepts[row](g, scores[i], (float)(scores[i] / 100), Color.White, time, reasons[i]);
                        g.Restore(still);
                    }
                }
                sheet.Save(path, ImageFormat.Png);
            }
        }
    }
}
