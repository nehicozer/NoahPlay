// ============================================================
//  NOAH PLAY - menu inicial: painel que abre a partir do cartao,
//  usado pelas configuracoes e pelo perfil. Tudo funciona igual
//  no controle, no teclado e no mouse, e cada mudanca vale na hora.
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        const int TabGeneral = 0, TabSound = 1, TabLook = 2, TabScreen = 3, TabPlus = 4;
        static readonly string[] TabNames = { "Geral", "Som", "Aparência", "Tela e TV", "Plus" };

        HomeView homeView = HomeView.Menu;
        HomeView panelShown = HomeView.Settings;  // o que o painel mostra enquanto fecha
        float panelT, contentAt = -10f, contentFrom;
        AssistForm.Canvas panelCanvas;
        bool mouseOnClose;

        // realce do item em foco: um so, que desliza de um para o outro
        float focusX, focusY, focusW, focusH, focusR;
        bool focusSnap = true;

        int settingsTab, settingsRow;
        bool draggingVolume;
        float volumeShown = -1f;
        readonly Dictionary<string, float> switchAt = new Dictionary<string, float>();

        // ================= abrir e fechar =================

        void OpenPanel(HomeView view)
        {
            homeInputAt = time;
            if (homeView == view) return;
            homeView = panelShown = view;
            homeItem = view == HomeView.Settings ? ItemSettings : ItemProfile;
            contentAt = -10f;
            focusSnap = true;
            volumeShown = -1f;
            switchAt.Clear();
            mouseOnClose = false;
            if (view == HomeView.Settings) { settingsRow = 0; sunshineOn = DetectSunshine(); }
            else EnterProfile();
            Sfx("confirmar");
            Invalidate();
        }

        bool panelFromLibrary; // aberto por atalho na biblioteca: ao fechar, volta para ela

        // F3 e F4: a mesma tela de configuracoes do menu, ja na aba certa e na opcao em uso
        void OpenSettings(int tab)
        {
            showHelp = false;
            bool library = !HomeOn;
            if (library) BackToHome();
            OpenPanel(HomeView.Settings);
            SetTab(tab);
            settingsRow = Math.Max(0, Rows().FindIndex(delegate(Row r) { return r.Chosen; }));
            focusSnap = true;
            panelFromLibrary = library;
            Invalidate();
        }

        void ClosePanel(bool sound)
        {
            if (panelFromLibrary) { Sfx("voltar"); LeaveHome(); return; }
            draggingVolume = false;
            nickEdit = null;
            homeView = HomeView.Menu;
            stageAt = time - StageSeconds;
            if (sound) Sfx("voltar");
            Invalidate();
        }

        RectangleF PanelRect()
        {
            float u = U, x = WallRect().X + 8f * u;
            return new RectangleF(x, 128f * u, W - 56f * u - x, H - 128f * u - 78f * u);
        }

        // Avanca as animacoes do painel. Devolve true enquanto algo anda.
        bool StepPanel(float dt, float step)
        {
            bool open = homeView != HomeView.Menu;
            if (!open && panelT <= 0f) return false;
            bool moving = panelT < 1f || !open;
            panelT = Clamp01(panelT + (open ? dt : -dt * 1.5f) / PanelSeconds);
            moving |= time - contentAt < 0.25f;
            float rad;
            RectangleF f = FocusRect(out rad);
            if (focusSnap) { focusX = f.X; focusY = f.Y; focusW = f.Width; focusH = f.Height; focusR = rad; focusSnap = false; moving = true; }
            float quick = 1f - (float)Math.Pow(1f - step, 1.6f);
            foreach (bool part in new bool[] { Near(ref focusX, f.X, quick, 0.3f), Near(ref focusY, f.Y, quick, 0.3f), Near(ref focusW, f.Width, quick, 0.3f), Near(ref focusH, f.Height, quick, 0.3f), Near(ref focusR, rad, quick, 0.3f) })
                moving |= part;
            if (panelShown == HomeView.Settings)
            {
                if (volumeShown < 0f) volumeShown = config.SoundVolume;
                moving |= Near(ref volumeShown, config.SoundVolume, quick, 0.3f);
                foreach (Row row in Rows())
                    if (row.On != null)
                    {
                        float at, want = row.On() ? 1f : 0f;
                        if (!switchAt.TryGetValue(row.Label, out at)) at = want;
                        moving |= Near(ref at, want, quick);
                        switchAt[row.Label] = at;
                    }
            }
            else moving |= StepProfile(quick);
            return moving;
        }

        KeyHint[] PanelHints()
        {
            if (homeView == HomeView.Profile) return ProfileHints();
            return new KeyHint[] { new KeyHint("A", "Enter", "Mudar"), new KeyHint("LB RB", "Q E", "Aba"), new KeyHint("B", "Esc", "Voltar") };
        }

        // ================= linhas de configuracao =================

        class Row
        {
            public string Label, Help, Value;
            public Func<bool> On;        // chave liga/desliga
            public bool Slider, Chosen;  // volume; opcao em uso
            public bool Pick;            // uma entre varias opcoes
            public Color Swatch, Swatch2;
            public Action Press;
            public Action<int> Step;
        }

        List<Row> Rows()
        {
            var list = new List<Row>();
            if (settingsTab == TabGeneral)
            {
                list.Add(new Row { Label = "Abrir no menu inicial", Help = "Desligado, o Noah vai direto para a biblioteca. O menu continua a um toque em B.",
                    On = delegate { return config.HomeMenu; }, Press = delegate { config.HomeMenu = !config.HomeMenu; config.Save(); Sfx("confirmar"); } });
                list.Add(new Row { Label = "Passar direto pelo iniciador", Help = "Alguns jogos abrem uma janela com um botão Jogar. O Noah aperta esse botão por você.",
                    On = delegate { return config.SkipLauncher; }, Press = delegate { config.SkipLauncher = !config.SkipLauncher; config.Save(); Sfx("confirmar"); } });
                list.Add(new Row { Label = "Procurar jogos de novo", Help = "Use depois de instalar ou remover um jogo.", Value = scanning ? "Procurando..." : allGames.Count + (allGames.Count == 1 ? " jogo" : " jogos"),
                    Press = delegate { Sfx("confirmar"); RefreshLibrary(); } });
                list.Add(new Row { Label = "Adicionar um jogo", Help = "Faltou algum? Escolha o programa ou o atalho dele e ele entra na biblioteca.", Value = "Escolher",
                    Press = delegate { Sfx("confirmar"); AddGame(); } });
                list.Add(new Row { Label = "Como usar o Noah", Help = "O manual: jogos, controle e TV, passo a passo.", Value = "Ler",
                    Press = delegate { Sfx("confirmar"); OpenManual(); } });
                list.Add(new Row { Label = "Controles e atalhos", Help = "Todos os botões do controle e as teclas do teclado.", Value = "Ver",
                    Press = delegate { Sfx("confirmar"); manualPage = -1; showHelp = true; } });
                list.Add(new Row { Label = "Atualizar o Noah", Help = "O Noah já se atualiza sozinho ao abrir. Aqui você procura na hora. Seus favoritos e capas continuam.", Value = updateChecking ? "Procurando..." : Updater.VersionText,
                    Press = delegate { Sfx("confirmar"); CheckUpdate(true); } });
            }
            else if (settingsTab == TabSound)
            {
                list.Add(new Row { Label = "Sons do Noah", Help = "Os sons ao navegar, abrir e fechar. Nunca tocam por cima de um jogo.",
                    On = delegate { return config.SoundOn; }, Press = delegate { config.SoundOn = !config.SoundOn; Sounds.Enabled = config.SoundOn; config.Save(); Sfx("confirmar"); } });
                list.Add(new Row { Label = "Volume", Help = "Use para os lados ou arraste com o mouse.", Slider = true, Value = config.SoundVolume + "%",
                    Step = delegate(int dir) { SetVolume(config.SoundVolume + dir * 5); }, Press = delegate { Sfx("confirmar"); } });
            }
            else if (settingsTab == TabLook)
            {
                for (int i = 0; i <= SkinNames.Length; i++)
                {
                    int mode = i;
                    var row = new Row { Pick = true, Chosen = skinMode == mode, Press = delegate { SetSkin(mode); } };
                    if (mode == 0) { row.Label = "Surpresa"; row.Help = "Uma aparência diferente a cada vez que o Noah abre."; row.Swatch = Color.FromArgb(255, 124, 165); row.Swatch2 = Color.FromArgb(70, 220, 255); }
                    else { row.Label = SkinNames[mode - 1]; row.Help = "Muda a cor e o fundo de todas as telas."; row.Swatch = Skins[mode - 1].Primary; row.Swatch2 = Skins[mode - 1].Secondary; }
                    if (mode != 1 && !Licenca.Plus) { row.Value = "Plus"; row.Help = "Esta aparência faz parte do Noah Plus."; }
                    list.Add(row);
                }
            }
            else if (settingsTab == TabPlus) PlusRows(list);
            else
            {
                Screen[] screens = Screen.AllScreens;
                string current = Screen.FromControl(this).DeviceName;
                for (int i = 0; i < screens.Length; i++)
                {
                    Screen s = screens[i];
                    list.Add(new Row { Label = "Tela " + (i + 1) + (s.Primary && screens.Length > 1 ? " (principal)" : ""), Pick = true, Chosen = s.DeviceName == current,
                        Value = s.Bounds.Width + " × " + s.Bounds.Height, Help = screens.Length > 1 ? "Onde o Noah aparece. A escolha fica guardada." : "O Noah já está na única tela ligada a este PC.",
                        Press = delegate { MoveToScreen(s); } });
                }
                list.Add(new Row { Label = "Jogar na TV", Value = !Licenca.Plus ? "Plus" : sunshineOn ? "Sunshine ligado" : "Preparar", Help = "Instala o que faltar no PC e o aviso no Fire TV. Pode refazer quando quiser; o Windows pede permissão.",
                    Press = delegate { Sfx("confirmar"); PrepareTv(); } });
                list.Add(new Row { Label = "PIN da TV", Value = !Licenca.Plus ? "Plus" : "Digitar", Help = "Para parear o Moonlight: digite o número que a TV mostrar. O Noah também abre esta tela sozinho.",
                    Press = delegate { Sfx("confirmar"); OpenPin(); } });
                list.Add(new Row { Label = "Jogo só na TV", On = delegate { return TvScreen.Enabled; }, Help = TvScreen.Installed
                    ? "O jogo aparece só na TV e o monitor fica livre. Jogos com antitrapaça abrem no monitor."
                    : "O Noah instala a tela virtual que falta; o Windows vai pedir permissão.",
                    Press = ToggleTvScreen });
                list.Add(new Row { Label = "Abrir ao ligar o controle", Help = "Quando um controle liga no Fire TV, o Noah abre na TV. Dá para cancelar em 5 segundos.",
                    On = delegate { return config.TvPadStart && Licenca.Plus; }, Press = delegate { if (!Licenca.Plus) { OfferPlus("Abrir o Noah pelo controle"); return; } config.TvPadStart = !config.TvPadStart; config.Save(); Tv.UpdateFireTv(config.TvPadStart); Sfx("confirmar"); } });
            }
            return list;
        }

        // o que aparece no cartao do menu: nome e valor separados por tab, um por linha
        string Summary()
        {
            Rectangle b = Screen.FromControl(this).Bounds;
            return "Sons\t" + (config.SoundOn ? "Ligados, volume " + config.SoundVolume + "%" : "Desligados") +
                "\nAparência\t" + (skinMode == 0 ? "Surpresa" : SkinNames[Math.Min(skinMode, SkinNames.Length) - 1]) +
                "\nTela\t" + b.Width + " × " + b.Height +
                "\nTV\t" + (!Licenca.Plus ? "Noah Plus" : sunshineOn ? "Pronta para o Moonlight" : "Sunshine desligado");
        }

        void SetVolume(int volume)
        {
            volume = Math.Max(0, Math.Min(100, volume));
            if (volume == config.SoundVolume) return;
            config.SoundVolume = volume;
            Sounds.Volume = volume;
            if (!draggingVolume) { config.Save(); Sfx("mover"); }
            Invalidate();
        }

        void SetSkin(int mode)
        {
            if (mode != 1 && !Licenca.Plus) { OfferPlus("Essa aparência"); return; }
            skinMode = mode;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SkinPreferencePath));
                File.WriteAllText(SkinPreferencePath, mode == 0 ? "random" : SkinKeys[mode - 1]);
            }
            catch (Exception ex) { Log.Error("salvar preferencia de skin", ex); }
            // a tela atual se dissolve na nova, em vez de trocar de uma vez
            var before = new AssistForm.Canvas(homeCanvas.Width, homeCanvas.Height);
            before.CopyFrom(homeCanvas);
            ApplySkin(mode == 0 ? RandomSkin() : mode - 1);
            ClearBackdropCaches();
            DisposeCanvas(ref homeOther);
            homeOther = before;
            homeAt = Math.Min(homeAt, time - EnterSeconds);
            otherAt = time;
            Sfx("favoritar");
            Invalidate();
        }

        void MoveToScreen(Screen target)
        {
            if (target.DeviceName == Screen.FromControl(this).DeviceName) { Sfx("confirmar"); return; }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DisplayPreferencePath));
                File.WriteAllText(DisplayPreferencePath, target.DeviceName);
            }
            catch (Exception ex) { Log.Error("salvar preferencia de tela", ex); }
            Sfx("confirmar");
            WindowState = FormWindowState.Normal;
            Bounds = target.Bounds;
            WindowState = FormWindowState.Maximized;
            focusSnap = true;
            Invalidate();
        }

        // ================= botoes e mouse =================

        void SetTab(int tab)
        {
            tab = (tab + TabNames.Length) % TabNames.Length;
            if (tab == settingsTab) return;
            contentFrom = tab > settingsTab ? 1f : -1f;
            settingsTab = tab;
            settingsRow = 0;
            contentAt = time;
            focusSnap = true;
            Sfx("categoria");
            Invalidate();
        }

        void MoveRow(int row, bool sound)
        {
            row = Math.Max(0, Math.Min(Rows().Count - 1, row));
            if (row == settingsRow) return;
            settingsRow = row;
            if (sound) Sfx("mover");
            Invalidate();
        }

        Row FocusedRow()
        {
            var rows = Rows();
            settingsRow = Math.Max(0, Math.Min(rows.Count - 1, settingsRow));
            return rows[settingsRow];
        }

        void PanelButton(Pad.Btn b)
        {
            Invalidate();
            if (homeView == HomeView.Profile) { ProfileButton(b); return; }
            Row row = FocusedRow();
            switch (b)
            {
                case Pad.Btn.Up: MoveRow(settingsRow - 1, true); break;
                case Pad.Btn.Down: MoveRow(settingsRow + 1, true); break;
                case Pad.Btn.LB: SetTab(settingsTab - 1); break;
                case Pad.Btn.RB: SetTab(settingsTab + 1); break;
                case Pad.Btn.Left: case Pad.Btn.Right:
                    int dir = b == Pad.Btn.Right ? 1 : -1;
                    if (row.Step != null) row.Step(dir);
                    else if (row.On != null && row.On() != (dir > 0)) row.Press();
                    break;
                case Pad.Btn.A: row.Press(); break;
                case Pad.Btn.B: case Pad.Btn.Back: case Pad.Btn.Start: ClosePanel(true); break;
            }
        }

        Point InPanel(Point p)
        {
            RectangleF r = PanelRect();
            return new Point(p.X - (int)r.X, p.Y - (int)r.Y);
        }

        void PanelMouseMove(Point p)
        {
            p = InPanel(p);
            if (draggingVolume) { DragVolume(p); return; }
            bool close = CloseRect().Contains(p);
            if (close != mouseOnClose) { mouseOnClose = close; Invalidate(); }
            if (homeView == HomeView.Profile) { ProfileMouseMove(p); return; }
            for (int i = Rows().Count - 1; i >= 0; i--) if (RowRect(i).Contains(p)) { MoveRow(i, true); return; }
        }

        // Devolve false quando o clique foi fora do painel.
        bool PanelMouseDown(Point p)
        {
            if (!PanelRect().Contains(p)) return false;
            p = InPanel(p);
            Invalidate();
            if (CloseRect().Contains(p)) { ClosePanel(true); return true; }
            if (homeView == HomeView.Profile) { ProfileMouseDown(p); return true; }
            for (int i = 0; i < TabNames.Length; i++) if (TabRect(i).Contains(p)) { SetTab(i); return true; }
            var rows = Rows();
            for (int i = 0; i < rows.Count; i++)
            {
                if (!RowRect(i).Contains(p)) continue;
                MoveRow(i, false);
                if (rows[i].Slider)
                {
                    if (p.X < VolumeRect(i).X - 24f * U) return true;
                    draggingVolume = true;
                    DragVolume(p);
                }
                else rows[i].Press();
                return true;
            }
            return true;
        }

        void DragVolume(Point p)
        {
            RectangleF bar = VolumeRect(settingsRow);
            SetVolume((int)Math.Round(Clamp01((p.X - bar.X) / bar.Width) * 20f) * 5);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!draggingVolume) return;
            draggingVolume = false;
            config.Save();
            Sfx("confirmar");
        }

        void PanelWheel(int dir)
        {
            if (homeView == HomeView.Profile) ProfileWheel(dir);
            else MoveRow(settingsRow + dir, true);
        }

        // ================= medidas (dentro do painel) =================

        const float PanelPad = 44f;

        RectangleF CloseRect() { float u = U; return new RectangleF(PanelRect().Width - 78f * u, 26f * u, 46f * u, 46f * u); }

        RectangleF TabRect(int i)
        {
            float u = U, side = PanelPad * u + 62f * u, gap = 10f * u;
            float w = (PanelRect().Width - side * 2f - gap * (TabNames.Length - 1)) / TabNames.Length;
            return new RectangleF(side + i * (w + gap), 98f * u, w, 50f * u);
        }

        // as linhas encolhem um pouco se houver muitas (telas ou skins)
        RectangleF RowRect(int i)
        {
            float u = U, top = 180f * u, room = PanelRect().Height - top - 84f * u;
            float pitch = Math.Min(92f * u, room / Math.Max(1, Rows().Count));
            return new RectangleF(PanelPad * u, top + i * pitch, PanelRect().Width - PanelPad * 2f * u, pitch - 12f * u);
        }

        RectangleF VolumeRect(int row)
        {
            float u = U;
            RectangleF r = RowRect(row);
            return new RectangleF(r.Right - 520f * u, r.Y + r.Height / 2f - 5f * u, 390f * u, 10f * u);
        }

        RectangleF FocusRect(out float rad)
        {
            rad = 18f * U;
            return panelShown == HomeView.Settings ? RowRect(settingsRow) : ProfileFocusRect(out rad);
        }

        // ================= desenho =================

        void DrawPanel(Graphics g, AssistForm.Canvas c, Rectangle clip)
        {
            float u = U, e = Ease(panelT);
            RectangleF to = PanelRect(), from = PlateRect();
            // a placa do cartao cresce ate virar o painel
            var box = new RectangleF(Lerp(from.X, to.X, e), Lerp(from.Y, to.Y, e), Lerp(from.Width, to.Width, e), Lerp(from.Height, to.Height, e));
            DrawPanelBox(g, box, 28f * u, Accent1);
            float seen = Clamp01((e - 0.6f) / 0.4f);
            if (seen <= 0f) return;
            g.Flush(FlushIntention.Sync);
            int w = (int)to.Width, h = (int)to.Height;
            if (panelCanvas == null || panelCanvas.Width != w || panelCanvas.Height != h)
            {
                DisposeCanvas(ref panelCanvas);
                panelCanvas = new AssistForm.Canvas(w, h);
            }
            using (Graphics p = Graphics.FromImage(panelCanvas.Bmp))
            {
                p.Clear(Color.Transparent);
                HomeQuality(p);
                if (panelShown == HomeView.Settings) DrawSettings(p, w, h); else DrawProfile(p, w, h);
            }
            c.Put(panelCanvas, new Rectangle(0, 0, w, h), (int)to.X, (int)to.Y + (int)(18f * u * (1f - seen)), seen, clip, false);
        }

        void DrawPanelTitle(Graphics g, string title)
        {
            float u = U;
            DrawText(g, title, F("Segoe UI", 34f * u, FontStyle.Bold), TextMain, new RectangleF(PanelPad * u, 19f * u, 600f * u, 60f * u), StringAlignment.Near, StringAlignment.Center, true);
            RectangleF r = CloseRect();
            FillRound(g, r, r.Height / 2f, Color.FromArgb(mouseOnClose ? 46 : 16, 255, 255, 255));
            float d = 7.5f * u, cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (var pen = new Pen(FooterColor, 2.4f * u))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d);
            }
        }

        void DrawFocus(Graphics g)
        {
            float u = U;
            var r = new RectangleF(focusX, focusY, focusW, focusH);
            for (int k = 4; k >= 1; k--) FillRound(g, RectangleF.Inflate(r, k * 1.6f * u, k * 1.6f * u), focusR + k * 1.6f * u, A(Accent1, 12));
            using (var path = Round(r, focusR))
            using (var fill = new LinearGradientBrush(RectangleF.Inflate(r, 2f, 2f), A(Accent1, 58), A(Accent1, 20), 0f))
            using (var pen = new Pen(Mix(Accent1, Color.White, 0.2f), Math.Max(1f, 2.2f * u))) { g.FillPath(fill, path); g.DrawPath(pen, path); }
        }

        void DrawSettings(Graphics g, int w, int h)
        {
            float u = U;
            DrawPanelTitle(g, "Configurações");

            bool onPad = PadHints;
            float ty = TabRect(0).Y + TabRect(0).Height / 2f;
            string left = onPad ? "LB" : "Q", right = onPad ? "RB" : "E";
            DrawButton(g, left, onPad, PanelPad * u, ty, ButtonWidth(g, left, onPad, u), u);
            float bw = ButtonWidth(g, right, onPad, u);
            DrawButton(g, right, onPad, w - PanelPad * u - bw, ty, bw, u);
            for (int i = 0; i < TabNames.Length; i++)
            {
                RectangleF r = TabRect(i);
                bool on = i == settingsTab;
                using (var path = Round(r, r.Height / 2f))
                {
                    if (on) using (var fill = new LinearGradientBrush(RectangleF.Inflate(r, 2f, 2f), Accent1, Accent2, 0f)) g.FillPath(fill, path);
                    else using (var fill = new SolidBrush(Color.FromArgb(15, 255, 255, 255))) g.FillPath(fill, path);
                }
                DrawText(g, TabNames[i], F("Segoe UI Semibold", 20f * u, FontStyle.Regular), on ? Color.FromArgb(10, 14, 36) : FooterColor, r, StringAlignment.Center, StringAlignment.Center, true);
            }

            var rows = Rows();
            Row focused = FocusedRow();
            float t = Ease((time - contentAt) / 0.22f);
            GraphicsState state = g.Save();
            g.TranslateTransform(44f * u * contentFrom * (1f - t), 0f);
            for (int i = 0; i < rows.Count; i++) FillRound(g, RowRect(i), 18f * u, Color.FromArgb(11, 255, 255, 255));
            DrawFocus(g);
            for (int i = 0; i < rows.Count; i++) DrawRow(g, rows[i], RowRect(i), i, i == settingsRow, (int)(255 * t));
            g.Restore(state);
            DrawFooterText(g, focused.Help, FooterFont(19f * u), A(FooterColor, (int)(255 * t)), new RectangleF(PanelPad * u + 4f * u, RowRect(rows.Count - 1).Bottom + 20f * u, w - PanelPad * 2f * u, 34f * u), StringAlignment.Near);
        }

        void DrawRow(Graphics g, Row row, RectangleF r, int index, bool on, int alpha)
        {
            float u = U, cy = r.Y + r.Height / 2f, x = r.X + 26f * u, end = r.Right - 26f * u;
            if (row.Pick && row.Swatch != Color.Empty)
            {
                var s = new RectangleF(x, cy - 17f * u, 58f * u, 34f * u);
                using (var path = Round(s, 11f * u))
                using (var fill = new LinearGradientBrush(RectangleF.Inflate(s, 2f, 2f), A(row.Swatch, alpha), A(row.Swatch2, alpha), 20f)) g.FillPath(fill, path);
                x = s.Right + 20f * u;
            }
            DrawText(g, row.Label, F("Segoe UI Semibold", 23f * u, FontStyle.Regular), A(on ? Color.White : FooterColor, alpha), new RectangleF(x, r.Y, r.Width * 0.62f, r.Height), StringAlignment.Near, StringAlignment.Center, true);
            Font small = F("Segoe UI Semibold", 20f * u, FontStyle.Regular);
            if (row.On != null)
            {
                float at;
                if (!switchAt.TryGetValue(row.Label, out at)) at = row.On() ? 1f : 0f;
                var s = new RectangleF(end - 68f * u, cy - 18f * u, 68f * u, 36f * u);
                FillRound(g, s, 18f * u, A(Mix(Color.FromArgb(58, 68, 92), Accent1, at), alpha));
                float d = 28f * u, kx = Lerp(s.X + 4f * u, s.Right - 4f * u - d, at);
                using (var shade = new SolidBrush(Color.FromArgb(alpha / 4, 0, 0, 0))) g.FillEllipse(shade, kx, s.Y + 6f * u, d, d);
                using (var knob = new SolidBrush(A(Color.White, alpha))) g.FillEllipse(knob, kx, s.Y + 4f * u, d, d);
                DrawText(g, row.On() ? "Ligado" : "Desligado", small, A(TextSub, alpha), new RectangleF(s.X - 176f * u, r.Y, 160f * u, r.Height), StringAlignment.Far, StringAlignment.Center, true);
                return;
            }
            if (row.Slider)
            {
                RectangleF bar = VolumeRect(index);
                float full = bar.Width * Clamp01(volumeShown / 100f);
                FillRound(g, bar, 5f * u, Color.FromArgb(alpha * 60 / 255, 255, 255, 255));
                if (full > 2f)
                    using (var path = Round(new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, full), bar.Height), 5f * u))
                    using (var fill = new LinearGradientBrush(RectangleF.Inflate(bar, 2f, 2f), A(Accent2, alpha), A(Accent1, alpha), 0f)) g.FillPath(fill, path);
                float d = 28f * u;
                using (var shade = new SolidBrush(Color.FromArgb(alpha / 3, 0, 0, 0))) g.FillEllipse(shade, bar.X + full - d / 2f, cy - d / 2f + 2f * u, d, d);
                using (var knob = new SolidBrush(A(Color.White, alpha))) g.FillEllipse(knob, bar.X + full - d / 2f, cy - d / 2f, d, d);
                DrawText(g, row.Value, small, A(Color.White, alpha), new RectangleF(end - 90f * u, r.Y, 90f * u, r.Height), StringAlignment.Far, StringAlignment.Center, true);
                return;
            }
            if (row.Pick)
            {
                float d = 28f * u;
                var dot = new RectangleF(end - d, cy - d / 2f, d, d);
                if (row.Chosen)
                {
                    using (var fill = new SolidBrush(A(Accent1, alpha))) g.FillEllipse(fill, dot);
                    using (var pen = new Pen(A(Color.FromArgb(10, 14, 36), alpha), 3.2f * u))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new PointF[] { new PointF(dot.X + 8f * u, cy + 0.5f * u), new PointF(dot.X + 12.5f * u, cy + 5f * u), new PointF(dot.X + 20.5f * u, cy - 4.5f * u) });
                    }
                }
                else using (var pen = new Pen(Color.FromArgb(alpha * 110 / 255, 255, 255, 255), 2.2f * u)) g.DrawEllipse(pen, RectangleF.Inflate(dot, -1.5f * u, -1.5f * u));
                end = dot.X - 18f * u;
            }
            if (!string.IsNullOrEmpty(row.Value))
                DrawText(g, row.Value, small, A(row.Pick ? TextSub : Mix(Accent1, Color.White, 0.45f), alpha), new RectangleF(end - 320f * u, r.Y, 320f * u, r.Height), StringAlignment.Far, StringAlignment.Center, true);
        }
    }
}
