// ============================================================
//  NOAH PLAY - teclado na tela, para escrever so com o controle
//  Serve para qualquer campo de texto: quem usa diz onde ele fica,
//  repassa os botoes e recebe cada letra por Typed.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoahPlay
{
    public partial class MainForm
    {
        class OnScreenKeyboard
        {
            const string Shift = "Maiúscula", Space = "Espaço", Erase = "Apagar", Done = "Pronto";
            static readonly string[] Letters = { "1234567890-", "qwertyuiop!", "asdfghjklç:", "zxcvbnm,.?à", "áéíóúãõâêô/" };
            static readonly string[] Commands = { Shift, Space, Erase, Done };
            static readonly float[] CommandStart = { 0f, 2.5f, 6.5f, 8.75f, 11f }; // em colunas
            const int Columns = 11;

            public event Action<string> Typed;   // letra nova
            public event Action Erased, Finished;
            public bool Upper;

            readonly MainForm owner;
            RectangleF area;
            int row = 1, col = 0;

            public OnScreenKeyboard(MainForm main) { owner = main; }

            public void Place(RectangleF where) { area = where; }

            // ================= teclas =================

            int Count(int r) { return r < Letters.Length ? Columns : Commands.Length; }

            RectangleF KeyRect(int r, int c)
            {
                float gap = 8f * owner.U, h = (area.Height + gap) / (Letters.Length + 1), w = (area.Width + gap) / Columns;
                float x0 = r < Letters.Length ? c : CommandStart[c], x1 = r < Letters.Length ? c + 1 : CommandStart[c + 1];
                return new RectangleF(area.X + x0 * w, area.Y + r * h, (x1 - x0) * w - gap, h - gap);
            }

            string Label(int r, int c)
            {
                if (r >= Letters.Length) return Commands[c];
                string s = Letters[r][c].ToString();
                return Upper ? s.ToUpperInvariant() : s;
            }

            void Press()
            {
                string key = Label(row, col);
                if (row < Letters.Length) Type(key);
                else if (key == Shift) { Upper = !Upper; owner.Sfx("mover"); }
                else if (key == Space) Type(" ");
                else if (key == Erase) { if (Erased != null) Erased(); }
                else if (Finished != null) Finished();
            }

            void Type(string s)
            {
                owner.Sfx("mover");
                Upper = false;
                if (Typed != null) Typed(s);
            }

            public void Navigate(Pad.Btn b)
            {
                int rows = Letters.Length + 1;
                if (b == Pad.Btn.Left || b == Pad.Btn.Right)
                    col = (col + (b == Pad.Btn.Left ? -1 : 1) + Count(row)) % Count(row);
                else if (b == Pad.Btn.Up || b == Pad.Btn.Down)
                {
                    // passa para a tecla que esta mais perto do mesmo lugar da tela
                    RectangleF from = KeyRect(row, col);
                    float x = from.X + from.Width / 2f;
                    row = (row + (b == Pad.Btn.Up ? -1 : 1) + rows) % rows;
                    float best = float.MaxValue;
                    for (int c = 0; c < Count(row); c++)
                    {
                        RectangleF k = KeyRect(row, c);
                        float d = x < k.X ? k.X - x : x > k.Right ? x - k.Right : 0f;
                        if (d < best) { best = d; col = c; }
                    }
                }
                else if (b == Pad.Btn.A) { Press(); return; }
                else if (b == Pad.Btn.X) { if (Erased != null) Erased(); return; }
                else if (b == Pad.Btn.Y) { Type(" "); return; }
                else if (b == Pad.Btn.LB || b == Pad.Btn.RB) Upper = !Upper;
                else if (b == Pad.Btn.B || b == Pad.Btn.Start || b == Pad.Btn.Back) { if (Finished != null) Finished(); return; }
                else return;
                owner.Sfx("mover");
            }

            bool Find(PointF p)
            {
                for (int r = 0; r <= Letters.Length; r++)
                    for (int c = 0; c < Count(r); c++)
                        if (KeyRect(r, c).Contains(p)) { row = r; col = c; return true; }
                return false;
            }

            public void Hover(PointF p) { Find(p); }
            public void Click(PointF p) { if (Find(p)) Press(); }

            // ================= desenho =================

            public KeyHint[] Hints()
            {
                return new KeyHint[] {
                    new KeyHint("A", "Enter", "Digitar"), new KeyHint("X", "Backspace", "Apagar"), new KeyHint("Y", "Espaço", "Espaço"),
                    new KeyHint("LB", "Shift", "Maiúscula"), new KeyHint("B", "Esc", "Pronto")
                };
            }

            public void Draw(Graphics g)
            {
                float u = owner.U;
                Font letter = owner.F("Segoe UI", 21f * u, FontStyle.Bold), word = owner.F("Segoe UI", 16f * u, FontStyle.Bold);
                for (int r = 0; r <= Letters.Length; r++)
                    for (int c = 0; c < Count(r); c++)
                    {
                        bool focus = r == row && c == col, command = r == Letters.Length;
                        bool lit = command && c == 0 && Upper;
                        RectangleF k = KeyRect(r, c);
                        float rad = 11f * u;
                        if (focus)
                        {
                            for (int i = 3; i >= 1; i--) FillRound(g, RectangleF.Inflate(k, i * 2.4f * u, i * 2.4f * u), rad + i * 2.4f * u, A(Accent1, 24));
                            using (var path = Round(k, rad))
                            using (var fill = new LinearGradientBrush(RectangleF.Inflate(k, 1f, 1f), Accent1, Accent2, 25f)) g.FillPath(fill, path);
                        }
                        else
                        {
                            FillRound(g, k, rad, lit ? A(Accent1, 70) : Color.FromArgb(command ? 24 : 15, 255, 255, 255));
                            StrokeRound(g, k, rad, lit ? A(Accent1, 200) : Color.FromArgb(34, 255, 255, 255), 1.1f * u);
                        }
                        DrawText(g, Label(r, c), command ? word : letter, focus ? Color.FromArgb(10, 14, 40) : TextMain, k, StringAlignment.Center, StringAlignment.Center, true);
                    }
            }
        }
    }
}
