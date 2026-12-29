// ============================================================
//  NOAH PLAY - aviso no Fire TV
//  O Noah do PC abre esta tela pela rede. OK no controle remoto vai
//  direto para o Moonlight; Voltar, ou esperar, fecha o aviso.
// ============================================================
package com.noahplay.tv;

import android.content.Intent;
import android.os.Bundle;
import android.os.Handler;
import android.view.View;

public class Aviso extends Cartao {
    private static final long FECHA_SOZINHO = 45000;

    private final Handler relogio = new Handler();
    private final Runnable fechar = new Runnable() {
        @Override public void run() { finish(); }
    };

    @Override
    protected void onCreate(Bundle estado) {
        super.onCreate(estado);
        montar();
    }

    // Com "titulo" e "texto", e so um recado do PC; sem eles, o convite para jogar.
    private void montar() {
        String recado = getIntent().getStringExtra("titulo"), detalhe = getIntent().getStringExtra("texto");
        botoes.removeAllViews();
        if (recado != null) escrever(recado, detalhe == null ? "" : detalhe);
        else {
            escrever("Noah Play aberto no PC", "Aperte OK para jogar nesta TV.");
            botao("Jogar na TV", new View.OnClickListener() {
                @Override public void onClick(View v) { jogar(); }
            });
        }
        botao(recado != null ? "Fechar" : "Agora não", new View.OnClickListener() {
            @Override public void onClick(View v) { finish(); }
        });
        relogio.removeCallbacks(fechar);
        relogio.postDelayed(fechar, FECHA_SOZINHO);
    }

    @Override
    protected void onNewIntent(Intent novo) {
        super.onNewIntent(novo);
        setIntent(novo);
        montar();
    }

    @Override
    protected void onDestroy() {
        relogio.removeCallbacks(fechar);
        super.onDestroy();
    }

    private void jogar() {
        try {
            startActivity(Moonlight.abrir(this, getIntent().getStringExtra("pc"), getIntent().getStringExtra("jogo")));
            finish();
        } catch (RuntimeException semMoonlight) {
            texto.setText("Não consegui abrir o Moonlight neste aparelho.");
        }
    }
}
