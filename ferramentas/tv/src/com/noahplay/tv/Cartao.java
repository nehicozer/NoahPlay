// ============================================================
//  NOAH PLAY - o cartao que aparece na TV (marca, texto e botoes)
// ============================================================
package com.noahplay.tv;

import android.app.Activity;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.StateListDrawable;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

abstract class Cartao extends Activity {
    TextView titulo, texto;
    LinearLayout botoes;

    @Override
    protected void onCreate(Bundle estado) {
        super.onCreate(estado);
        setContentView(tela());
    }

    void escrever(String novoTitulo, String novoTexto) {
        titulo.setText(novoTitulo);
        texto.setText(novoTexto);
    }

    // o primeiro botao ja fica escolhido: basta o botao central
    void botao(String nome, View.OnClickListener acao) {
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
        LinearLayout.LayoutParams lugar = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        boolean primeiro = botoes.getChildCount() == 0;
        if (!primeiro) lugar.leftMargin = dp(12);
        botoes.addView(b, lugar);
        if (primeiro) b.requestFocus();
    }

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

        titulo = new TextView(this);
        titulo.setTextColor(Color.WHITE);
        titulo.setTextSize(24);
        coluna.addView(titulo);

        texto = new TextView(this);
        texto.setTextColor(Color.rgb(190, 205, 215));
        texto.setTextSize(16);
        texto.setPadding(0, dp(4), 0, dp(16));
        texto.setMaxWidth(dp(420));
        coluna.addView(texto);

        botoes = new LinearLayout(this);
        coluna.addView(botoes);
        cartao.addView(coluna);

        FrameLayout raiz = new FrameLayout(this);
        raiz.setBackgroundColor(Color.argb(150, 0, 0, 0));
        raiz.addView(cartao, new FrameLayout.LayoutParams(FrameLayout.LayoutParams.WRAP_CONTENT,
                FrameLayout.LayoutParams.WRAP_CONTENT, Gravity.CENTER));
        return raiz;
    }

    private GradientDrawable forma(int cor) {
        GradientDrawable d = new GradientDrawable();
        d.setColor(cor);
        d.setCornerRadius(dp(10));
        return d;
    }
}
