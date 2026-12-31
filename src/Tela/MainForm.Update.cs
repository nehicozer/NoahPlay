// ============================================================
//  NOAH PLAY - aviso de versao nova e atualizacao
//  Ao abrir, procura e baixa sem avisar, e troca quando a pessoa nao esta mexendo.
//  Se um jogo abrir antes, a troca fica para a proxima abertura, logo no comeco.
//  F8, ou LB na ajuda, procura na hora e ai pergunta: A (ou Enter) atualiza, B deixa.
// ============================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        Updater.Info updateFound;      // versao nova esperando resposta
        bool updateAsking;            // pergunta na tela
        bool updateChecking;
        bool updateAskedNow;          // a pessoa pediu esta busca (so na thread da tela)
        volatile bool updateRunning;  // baixando e trocando
        string updateStep = "";
        double updateAskedMs;
        bool updateGamePlayed;        // um jogo ja abriu: o Noah nao se fecha mais sozinho nesta vez
        const double UpdateQuietMs = 4000;
        RectangleF updateYesRect = RectangleF.Empty;

        public bool Opening { get { return splashActive || InSplashGuard(); } }
        bool UpdateOnScreen { get { return updateAsking || updateRunning; } }

        void StartUpdateCheck()
        {
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                // fechar no meio da troca deixaria a pasta pela metade
                if (updateRunning && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            };
            if (Updater.Restarted) ToastWhenFree("Noah atualizado.");
            Updater.Info waiting = Updater.Waiting(); // baixada na vez passada: nao depende da internet
            if (waiting != null) UpdateAlone(waiting, 0);
            else if (Updater.Commit.Length > 0) CheckUpdate(false);
        }

        void CheckUpdate(bool asked)
        {
            if (UpdateOnScreen) return;
            if (updateChecking)
            {
                // a busca automatica pode estar esperando para tentar de novo
                if (asked && !updateAskedNow)
                {
                    updateAskedNow = true;
                    Toast("Procurando versão nova...");
                    Invalidate();
                    Updater.Hurry.Set();
                }
                return;
            }
            if (Updater.Commit.Length == 0)
            {
                Toast("Esta cópia é de desenvolvimento e não se atualiza sozinha.");
                Invalidate();
                return;
            }
            updateChecking = true;
            updateAskedNow = asked;
            Updater.Hurry.Reset();
            if (asked) { Toast("Procurando versão nova..."); Invalidate(); }
            Thread t = new Thread(delegate()
            {
                Updater.Info info = null;
                bool failed = false;
                try
                {
                    if (!asked) Updater.Hurry.WaitOne(4000); // a abertura do app vem primeiro
                    info = Updater.CheckWithRetry(asked);
                    if (!asked && info != null)
                    {
                        if (!info.Newer || Updater.Refused(info.Commit)) info = null;
                        else Updater.Prepare(info, delegate { });
                    }
                }
                catch (Exception ex) { failed = true; Log.Error("procurar versao nova", ex); }
                Ui(delegate
                {
                    updateChecking = false;
                    if (info != null && !failed)
                    {
                        if (updateAskedNow) { updateFound = info; AskWhenFree(); }
                        else UpdateAlone(info, UpdateQuietMs);
                    }
                    else if (updateAskedNow)
                    {
                        Toast(failed ? "Não consegui procurar. Confira a internet." : "O Noah já está na última versão.");
                        Invalidate();
                    }
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        // Espera a biblioteca ficar livre: nada da atualizacao aparece por cima de um jogo.
        // "go" devolve false para continuar esperando.
        void WhenFree(Func<bool> go)
        {
            var wait = new System.Windows.Forms.Timer();
            wait.Interval = 300;
            wait.Tick += delegate
            {
                if (splashActive || InSplashGuard() || launching != null || (showHelp && !ManualOpen) || exitConfirm || preparingTv ||
                    feedback != null || assist != null || pinForm != null || NickEditing || !Focused) return;
                if (go()) wait.Dispose();
            };
            wait.Start();
        }

        void AskWhenFree()
        {
            WhenFree(delegate
            {
                updateAsking = true;
                updateAskedMs = frameClock.Elapsed.TotalMilliseconds;
                Sfx("aviso");
                Invalidate();
                return true;
            });
        }

        // Troca sem perguntar, depois de "quietMs" sem ninguem mexer.
        void UpdateAlone(Updater.Info info, double quietMs)
        {
            WhenFree(delegate
            {
                if (updateGamePlayed || UpdateOnScreen || updateChecking) return true; // fica para a proxima abertura
                if (frameClock.Elapsed.TotalMilliseconds - lastInputMs < quietMs) return false;
                updateFound = info;
                RunUpdate();
                Invalidate();
                return true;
            });
        }

        void ToastWhenFree(string text)
        {
            WhenFree(delegate { Toast(text); Invalidate(); return true; });
        }

        void AnswerUpdate(bool yes)
        {
            // um botao que ja estava sendo apertado nao pode responder a pergunta
            if (frameClock.Elapsed.TotalMilliseconds - updateAskedMs < 800) return;
            updateAsking = false;
            Sfx(yes ? "confirmar" : "voltar");
            if (yes) RunUpdate();
            else { Toast("Tudo bem. Para atualizar depois: LB na Ajuda, ou F8."); updateFound = null; }
            Invalidate();
        }

        void RunUpdate()
        {
            Updater.Info info = updateFound;
            updateFound = null;
            updateRunning = true;
            updateStep = "Baixando...";
            Thread t = new Thread(delegate()
            {
                string error = "";
                try
                {
                    Updater.Install(info, delegate(string step) { Ui(delegate { updateStep = step; }); });
                    Ui(delegate { updateStep = "Abrindo a versão nova..."; LeaveTop(); });
                    if (!Updater.Restart(info.Commit)) error = "A versão nova não abriu. Voltei para a anterior.";
                }
                catch (Exception ex)
                {
                    Log.Error("atualizar", ex);
                    error = "Não consegui atualizar. O Noah continua na versão de antes.";
                }
                Ui(delegate
                {
                    updateRunning = false;
                    if (error.Length == 0) { ExitNow("a versao nova ja abriu"); return; }
                    RestoreMain();
                    Toast(error);
                    toastUntil = time + 8f;
                    Invalidate();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        // ================= botoes, teclado e mouse =================

        // Devolvem true quando a atualizacao cuidou da entrada.
        bool UpdateButton(Pad.Btn b)
        {
            if (updateAsking)
            {
                if (b == Pad.Btn.A) AnswerUpdate(true);
                else if (b == Pad.Btn.B || b == Pad.Btn.Back) AnswerUpdate(false);
            }
            else if (showHelp && b == Pad.Btn.LB && !updateRunning)
            {
                showHelp = false;
                CheckUpdate(true);
            }
            else return updateRunning;
            return true;
        }

        bool UpdateKey(Keys key)
        {
            if (updateAsking)
            {
                if (key == Keys.Enter || key == Keys.Space) AnswerUpdate(true);
                else if (key == Keys.Escape || key == Keys.Back) AnswerUpdate(false);
                return true;
            }
            if (updateRunning) return true;
            if (key != Keys.F8 || launching != null || splashActive || exitConfirm) return false;
            showHelp = false;
            CheckUpdate(true);
            return true;
        }

        bool UpdateClick(Point p)
        {
            if (updateAsking) AnswerUpdate(updateYesRect.Contains(p));
            return UpdateOnScreen;
        }

        // ================= desenho =================

        void DrawUpdate(Graphics g)
        {
            if (!UpdateOnScreen) return;
            float u = U;
            using (var dim = new SolidBrush(Color.FromArgb(186, 5, 7, 20))) g.FillRectangle(dim, 0, 0, W, H);
            float pw = Math.Min(W - 60f * u, 760f * u), ph = 400f * u;
            var p = new RectangleF((W - pw) / 2f, (H - ph) / 2f, pw, ph);
            DrawPanelBox(g, p, 28f * u, Accent1);
            float x = p.X + 44f * u, w = pw - 88f * u;

            DrawText(g, updateRunning ? "Atualizando o Noah" : "Tem versão nova do Noah", F("Segoe UI", 34f * u, FontStyle.Bold), TextMain,
                new RectangleF(x, p.Y + 34f * u, w, 48f * u), StringAlignment.Center, StringAlignment.Center, true);
            var body = F("Segoe UI", 22f * u, FontStyle.Regular);
            if (updateRunning)
            {
                DrawText(g, updateStep, body, TextSub, new RectangleF(x, p.Y + 130f * u, w, 36f * u), StringAlignment.Center, StringAlignment.Center, true);
                var bar = new RectangleF(x, p.Y + 200f * u, w, 10f * u);
                FillRound(g, bar, 5f * u, Color.FromArgb(28, 255, 255, 255));
                float run = w * 0.3f, pos = (float)(0.5 - 0.5 * Math.Cos(time * 2.2f)) * (w - run);
                FillRound(g, new RectangleF(bar.X + pos, bar.Y, run, bar.Height), 5f * u, Accent1);
                DrawText(g, "O Noah fecha e abre de novo sozinho. Seus favoritos e capas continuam aqui.", F("Segoe UI", 18f * u, FontStyle.Regular), TextSub,
                    new RectangleF(x, p.Y + 256f * u, w, 70f * u), StringAlignment.Center, StringAlignment.Near, false);
                return;
            }

            float y = p.Y + 104f * u;
            if (!updateFound.Newer)
            {
                DrawText(g, "Esta cópia tem mudanças que não estão na versão oficial. Atualizar troca pela versão oficial.", body, TextSub,
                    new RectangleF(x, y, w, 120f * u), StringAlignment.Center, StringAlignment.Near, false);
            }
            else
            {
                for (int i = 0; i < updateFound.News.Count && i < 3; i++, y += 38f * u)
                    DrawText(g, "•  " + updateFound.News[i], body, TextSub, new RectangleF(x, y, w, 36f * u), StringAlignment.Near, StringAlignment.Center, true);
                if (updateFound.News.Count > 3)
                    DrawText(g, "e mais " + (updateFound.News.Count - 3), F("Segoe UI", 18f * u, FontStyle.Regular), TextMuted,
                        new RectangleF(x, y, w, 30f * u), StringAlignment.Near, StringAlignment.Center, true);
            }

            float gap = 18f * u, bw = (w - gap) / 2f, bh = 64f * u, by = p.Bottom - 40f * u - bh;
            var later = new RectangleF(x, by, bw, bh);
            updateYesRect = new RectangleF(x + bw + gap, by, bw, bh);
            var font = F("Segoe UI", 22f * u, FontStyle.Bold);
            FillRound(g, later, 18f * u, Color.FromArgb(20, 255, 255, 255));
            StrokeRound(g, later, 18f * u, Color.FromArgb(64, 255, 255, 255), Math.Max(1f, 1.2f * u));
            DrawText(g, "B   Depois", font, Color.FromArgb(228, 218, 226, 250), later, StringAlignment.Center, StringAlignment.Center, true);
            FillRound(g, updateYesRect, 18f * u, Accent1);
            DrawText(g, "A   Atualizar", font, Color.FromArgb(255, 10, 18, 30), updateYesRect, StringAlignment.Center, StringAlignment.Center, true);
        }
    }
}
