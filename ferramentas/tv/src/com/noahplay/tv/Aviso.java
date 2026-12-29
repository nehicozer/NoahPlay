// ============================================================
//  NOAH PLAY - aviso no Fire TV
//  O Noah do PC abre esta tela pela rede. OK no controle remoto vai
//  direto para o Moonlight; Voltar, ou esperar, fecha o aviso.
// ============================================================
package com.noahplay.tv;

import android.app.Activity;
import android.content.Intent;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.StateListDrawable;
import android.os.Bundle;
import android.os.Handler;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

public class Aviso extends Activity {
    private static final String MOONLIGHT = "com.limelight";
    private static final long FECHA_SOZINHO = 45000;

    private final Handler relogio = new Handler();
    private final Runnable fechar = new Runnable() {
        @Override public void run() { finish(); }
    };
    private TextView texto;
    private Button jogar;

    @Override
    protected void onCreate(Bundle estado) {
        super.onCreate(estado);
        setContentView(tela());
        jogar.requestFocus(); // o botao central ja cai em Jogar
        relogio.postDelayed(fechar, FECHA_SOZINHO);
    }

    @Override
    protected void onNewIntent(Intent novo) {
        super.onNewIntent(novo);
        setIntent(novo);
        relogio.removeCallbacks(fechar);
        relogio.postDelayed(fechar, FECHA_SOZINHO);
    }

    @Override
    protected void onDestroy() {
        relogio.removeCallbacks(fechar);
        super.onDestroy();
    }

    private void jogar() {
        String pc = getIntent().getStringExtra("pc");
        String jogo = getIntent().getStringExtra("jogo");
        try {
            startActivity(pc != null && jogo != null ? direto(pc, jogo) : inicio());
            finish();
        } catch (RuntimeException semMoonlight) {
            texto.setText("Não consegui abrir o Moonlight neste aparelho.");
        }
    }

    // atalho do proprio Moonlight: ja comeca a transmissao do Noah Play
    private Intent direto(String pc, String jogo) {
        Intent i = new Intent(Intent.ACTION_VIEW);
        i.setClassName(MOONLIGHT, MOONLIGHT + ".ShortcutTrampoline");
        i.putExtra("UUID", pc);
        i.putExtra("AppId", jogo);
        i.putExtra("AppName", "Noah Play");
        i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TASK);
        return i;
    }

    // primeira vez: lista de computadores, onde o acesso e aprovado
    private Intent inicio() {
        Intent i = getPackageManager().getLeanbackLaunchIntentForPackage(MOONLIGHT);
        if (i == null) i = getPackageManager().getLaunchIntentForPackage(MOONLIGHT);
        if (i == null) throw new IllegalStateException("Moonlight ausente");
        return i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
    }

    // ================= desenho =================

    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }

    private View tela() {
        LinearLayout cartao = new LinearLayout(this);
        cartao.setOrientation(LinearLayout.HORIZONTAL);
        cartao.setGravity(Gravity.CENTER_VERTICAL);
        cartao.setPadding(dp(28), dp(24), dp(32), dp(24));
        GradientDrawable fundo = new GradientDrawable(GradientDrawable.Orientation.TL_BR,
                new int[] { Color.rgb(24, 62, 84), Color.rgb(9, 13, 26) });
        fundo.setCornerRadius(dp(18));
        cartao.setBackground(fundo);

        ImageView marca = new ImageView(this);
        marca.setImageResource(R.drawable.marca);
        cartao.addView(marca, new LinearLayout.LayoutParams(dp(96), dp(96)));

        LinearLayout coluna = new LinearLayout(this);
        coluna.setOrientation(LinearLayout.VERTICAL);
        coluna.setPadding(dp(24), 0, 0, 0);

        TextView titulo = new TextView(this);
        titulo.setText("Noah Play aberto no PC");
        titulo.setTextColor(Color.WHITE);
        titulo.setTextSize(24);
        coluna.addView(titulo);

        texto = new TextView(this);
        texto.setText("Aperte OK para jogar nesta TV.");
        texto.setTextColor(Color.rgb(190, 205, 215));
        texto.setTextSize(16);
        texto.setPadding(0, dp(4), 0, dp(16));
        coluna.addView(texto);

        LinearLayout botoes = new LinearLayout(this);
        jogar = botao("Jogar na TV", new View.OnClickListener() {
            @Override public void onClick(View v) { jogar(); }
        });
        botoes.addView(jogar);
        LinearLayout.LayoutParams ao_lado = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        ao_lado.leftMargin = dp(12);
        botoes.addView(botao("Agora não", new View.OnClickListener() {
            @Override public void onClick(View v) { finish(); }
        }), ao_lado);
        coluna.addView(botoes);
        cartao.addView(coluna);

        FrameLayout raiz = new FrameLayout(this);
        raiz.setBackgroundColor(Color.argb(150, 0, 0, 0));
        raiz.addView(cartao, new FrameLayout.LayoutParams(FrameLayout.LayoutParams.WRAP_CONTENT,
                FrameLayout.LayoutParams.WRAP_CONTENT, Gravity.CENTER));
        return raiz;
    }

    private Button botao(String nome, View.OnClickListener acao) {
        Button b = new Button(this);
        b.setText(nome);
        b.setAllCaps(false);
        b.setTextSize(17);
        b.setTextColor(Color.WHITE);
        b.setPadding(dp(22), dp(10), dp(22), dp(10));
        b.setFocusableInTouchMode(true);
        StateListDrawable fundo = new StateListDrawable();
        fundo.addState(new int[] { android.R.attr.state_focused }, forma(Color.rgb(22, 160, 110)));
        fundo.addState(new int[0], forma(Color.argb(40, 255, 255, 255)));
        b.setBackground(fundo);
        b.setOnClickListener(acao);
        return b;
    }

    private GradientDrawable forma(int cor) {
        GradientDrawable d = new GradientDrawable();
        d.setColor(cor);
        d.setCornerRadius(dp(10));
        return d;
    }
}
