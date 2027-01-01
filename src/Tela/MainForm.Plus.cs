// ============================================================
//  NOAH PLAY - Noah Plus na tela: aba nas configuracoes, a
//  janela da chave e o que fica travado no plano gratis
//  (jogar na TV e as outras aparencias).
// ============================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace NoahPlay
{
    public partial class MainForm
    {
        bool plusBusy;
        string plusTrocar = "";  // chave em uso em outro PC, esperando a pessoa confirmar a mudanca

        // chamado quando alguem pede algo que e do Plus
        void OfferPlus(string what)
        {
            if (launching != null) return;
            OpenSettings(TabPlus);
            Toast(what + " faz parte do Noah Plus.");
            toastUntil = time + 6f;
            Invalidate();
        }

        // o Plus entrou ou saiu: a aparencia escolhida volta (ou sai) na hora
        void PlusChanged()
        {
            LoadSkin();
            ClearBackdropCaches();
            focusSnap = true;
            Invalidate();
        }

        void PlusRows(List<Row> list)
        {
            bool plus = Licenca.Plus, test = Licenca.EmTeste;
            list.Add(new Row { Label = "Seu plano", Value = test ? "Teste: " + Licenca.DiasDeTeste + (Licenca.DiasDeTeste == 1 ? " dia" : " dias") : plus ? "Noah Plus" : "Grátis",
                Help = plus && !test ? "Obrigado por assinar! A TV e todas as aparências estão liberadas." : "O Plus libera jogar na TV e todas as aparências.",
                Press = delegate { Sfx("confirmar"); } });
            if (plusBusy) return;
            if (plusTrocar.Length > 0)
                list.Add(new Row { Label = "Mudar a chave para este PC", Value = "Mudar", Help = "O outro computador perde o Plus. Só dá para mudar uma vez a cada 30 dias.",
                    Press = delegate { Sfx("confirmar"); PlusBusy(); Licenca.Trocar(plusTrocar, PlusDone); } });
            if (!plus && Licenca.Chave.Length == 0)
                list.Add(new Row { Label = "Testar 7 dias de graça", Value = "Começar", Help = "Sem cartão e sem cadastro. Vale uma vez por computador.",
                    Press = delegate { Sfx("confirmar"); PlusBusy(); Licenca.Testar(PlusDone); } });
            if ((!plus || test) && Licenca.PaginaDeCompra.Length > 0)
                list.Add(new Row { Label = "Assinar o Noah Plus", Value = "Abrir o site", Help = "A chave chega no e-mail que você usar na compra.",
                    Press = delegate { Sfx("confirmar"); LeaveTop(); try { Process.Start(Licenca.PaginaDeCompra); } catch (Exception ex) { Log.Error("abrir a pagina de compra", ex); } } });
            if (Licenca.Chave.Length == 0 || !plus)
                list.Add(new Row { Label = "Ativar minha assinatura", Value = "Ativar", Help = "Escreva o e-mail da compra ou cole a sua chave.",
                    Press = delegate { Sfx("confirmar"); AskKey(); } });
            if (Licenca.Chave.Length > 0)
                list.Add(new Row { Label = "Copiar minha chave", Value = "Copiar", Help = "Guarde a chave: ela é pedida para usar o Plus em outro computador.",
                    Press = delegate
                    {
                        Sfx("confirmar");
                        try { Clipboard.SetText(Licenca.Chave); Toast("Chave copiada: " + Licenca.Chave); toastUntil = time + 12f; }
                        catch (Exception ex) { Log.Error("copiar a chave", ex); }
                    } });
            if (Licenca.Chave.Length > 0)
                list.Add(new Row { Label = "Tirar a chave deste PC", Value = "Tirar", Help = "Use antes de trocar ou formatar o computador. A chave só muda de PC uma vez a cada 30 dias.",
                    Press = delegate
                    {
                        Sfx("confirmar");
                        if (MessageBoxOnTop("Tirar a chave deste PC? O Plus sai daqui agora.")) { PlusBusy(); Licenca.Soltar(PlusDone); }
                    } });
        }

        void PlusBusy()
        {
            plusBusy = true;
            plusTrocar = "";
            Toast("Falando com o servidor...");
            toastUntil = time + 20f;
            Invalidate();
        }

        string keyTried = "";

        void PlusDone(string result, int days)
        {
            Ui(delegate
            {
                plusBusy = false;
                if (result == "em_uso") plusTrocar = keyTried;
                PlusChanged();
                Toast(result == "ok" ? (Licenca.EmTeste ? "Teste do Noah Plus ligado. Aproveite!" : Licenca.Plus ? "Noah Plus ligado. Obrigado!" : "Pronto, a chave saiu deste PC.") :
                    result == "em_uso" ? "Essa chave está em outro PC. Para usar aqui, escolha \"Mudar a chave para este PC\"." :
                    result == "troca_cedo" ? "Essa chave mudou de PC há pouco. Dá para mudar de novo em " + days + (days == 1 ? " dia." : " dias.") :
                    result == "chave_errada" ? "Essa chave não existe. Confira o e-mail da compra." :
                    result == "email_nao_achado" ? "Não achei uma assinatura ativa nesse e-mail. Se acabou de pagar, espere alguns minutos." :
                    result == "email_usado" ? "Essa assinatura já está em outro PC. Para usar aqui, cole a chave dela." :
                    result == "vencida" ? "Essa assinatura não está mais ativa." :
                    result == "teste_acabou" ? "O teste de 7 dias já foi usado neste PC." :
                    result == "sem_internet" ? "Não consegui falar com o servidor. Confira a internet e tente de novo." :
                    "Não deu certo agora. Tente de novo em alguns minutos.");
                toastUntil = time + 8f;
                Invalidate();
            });
        }

        bool MessageBoxOnTop(string text)
        {
            pickingFile = true;
            try { return MessageBox.Show(this, text, "Noah Play", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; }
            finally { pickingFile = false; }
        }

        // a chave vem do e-mail, entao o natural e colar com o teclado
        void AskKey()
        {
            string typed;
            using (var box = new Form())
            using (var label = new Label())
            using (var input = new TextBox())
            using (var ok = new Button())
            using (var cancel = new Button())
            {
                box.Text = "Noah Plus";
                box.FormBorderStyle = FormBorderStyle.FixedDialog;
                box.MaximizeBox = box.MinimizeBox = false;
                box.StartPosition = FormStartPosition.CenterParent;
                box.TopMost = true;
                box.Font = new Font("Segoe UI", 12f);
                box.AutoScaleMode = AutoScaleMode.Dpi;
                box.ClientSize = new Size(460, 150);
                label.Text = "E-mail da compra, ou a sua chave:";
                label.SetBounds(20, 16, 420, 28);
                input.SetBounds(20, 50, 420, 32);
                input.MaxLength = 80;
                ok.Text = "Ativar"; ok.DialogResult = DialogResult.OK; ok.SetBounds(220, 100, 105, 34);
                cancel.Text = "Cancelar"; cancel.DialogResult = DialogResult.Cancel; cancel.SetBounds(335, 100, 105, 34);
                box.Controls.AddRange(new Control[] { label, input, ok, cancel });
                box.AcceptButton = ok;
                box.CancelButton = cancel;
                pickingFile = true;
                ShowCursorNow();
                try { if (box.ShowDialog(this) != DialogResult.OK) return; }
                finally { pickingFile = false; }
                typed = input.Text.Trim();
            }
            if (typed.Contains("@")) { PlusBusy(); Licenca.AtivarPorEmail(typed, PlusDone); return; }
            typed = Licenca.Limpar(typed);
            if (typed.Length == 0) return;
            keyTried = typed;
            PlusBusy();
            Licenca.Ativar(typed, PlusDone);
        }
    }
}
