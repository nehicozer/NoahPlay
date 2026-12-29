// ============================================================
//  NOAH PLAY - do Fire TV direto para o Noah do PC
//  Aberto pelo icone da tela inicial, comeca na hora. Aberto porque um
//  controle ligou (extra "controle"), conta 5 segundos e da para cancelar.
//  Se o PC estiver suspenso, acorda e espera.
// ============================================================
package com.noahplay.tv;

import android.content.Intent;
import android.content.SharedPreferences;
import android.os.Bundle;
import android.os.Handler;
import android.os.PowerManager;
import android.view.View;
import android.view.WindowManager;

public class Abrir extends Cartao {
    static final int CONTAGEM = 5;
    static final long ESPERA_PC = 60000;

    private final Handler relogio = new Handler();
    private long nasceu;
    private int tentativa; // resposta de uma tentativa antiga nao vale para a nova

    @Override
    protected void onCreate(Bundle estado) {
        super.onCreate(estado);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        comecar();
    }

    @Override
    protected void onNewIntent(Intent novo) {
        super.onNewIntent(novo);
        setIntent(novo);
        comecar();
    }

    // Com a TV dormindo, o Android para a tela por um instante enquanto acende: isso nao conta.
    // Saiu para outra tela: nada de abrir o Moonlight por cima dela depois.
    @Override
    protected void onStop() {
        super.onStop();
        if (System.currentTimeMillis() - nasceu < 3000 && !((PowerManager) getSystemService(POWER_SERVICE)).isInteractive()) return;
        parar();
        finish();
    }

    private void parar() {
        tentativa++;
        relogio.removeCallbacksAndMessages(null);
    }

    private void comecar() {
        parar();
        nasceu = System.currentTimeMillis();
        if (!getIntent().getBooleanExtra("controle", false)) { procurar(); return; }
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_TURN_SCREEN_ON | WindowManager.LayoutParams.FLAG_SHOW_WHEN_LOCKED);
        botoes.removeAllViews();
        botao("Abrir agora", new View.OnClickListener() {
            @Override public void onClick(View v) { parar(); procurar(); }
        });
        botaoFechar("Cancelar");
        contar(CONTAGEM);
    }

    private void contar(final int falta) {
        if (falta == 0) { procurar(); return; }
        escrever("Controle ligado", "Abrindo o Noah Play em " + falta + "...");
        relogio.postDelayed(new Runnable() {
            @Override public void run() { contar(falta - 1); }
        }, 1000);
    }

    private void procurar() {
        SharedPreferences g = Moonlight.guardado(this);
        final String ip = g.getString("ip", null), mac = g.getString("mac", null);
        if (ip == null) { ir(); return; } // o Moonlight procura do jeito dele
        final int esta = ++tentativa;
        botoes.removeAllViews();
        escrever("Noah Play", "Chamando o PC...");
        new Thread() {
            @Override public void run() {
                boolean achou = Rede.responde(ip, Rede.SUNSHINE, 1500);
                if (!achou) avisar(esta, new Runnable() {
                    @Override public void run() {
                        escrever("Acordando o PC", "Isso pode levar até um minuto.");
                        botaoFechar("Cancelar");
                    }
                });
                long fim = System.currentTimeMillis() + ESPERA_PC;
                while (!achou && esta == tentativa && System.currentTimeMillis() < fim) {
                    if (mac != null) Rede.acordar(ip, mac);
                    try { Thread.sleep(1000); } catch (InterruptedException e) { return; }
                    achou = Rede.responde(ip, Rede.SUNSHINE, 2000);
                }
                final boolean pronto = achou;
                avisar(esta, new Runnable() {
                    @Override public void run() { if (pronto) ir(); else semPc(); }
                });
            }
        }.start();
    }

    private void avisar(final int daTentativa, final Runnable acao) {
        relogio.post(new Runnable() {
            @Override public void run() { if (daTentativa == tentativa) acao.run(); }
        });
    }

    private void ir() {
        SharedPreferences g = Moonlight.guardado(this);
        try {
            startActivity(Moonlight.abrir(this, g.getString("pc", null), g.getString("jogo", null)));
            finish();
        } catch (RuntimeException semMoonlight) {
            botoes.removeAllViews();
            escrever("Falta o Moonlight", "Não consegui abrir o Moonlight neste aparelho.");
            botaoFechar("Fechar");
        }
    }

    private void semPc() {
        botoes.removeAllViews();
        escrever("O PC não respondeu", "Veja se ele está ligado e na mesma rede da TV.");
        botao("Tentar de novo", new View.OnClickListener() {
            @Override public void onClick(View v) { procurar(); }
        });
        botao("Abrir o Moonlight", new View.OnClickListener() {
            @Override public void onClick(View v) { ir(); }
        });
    }

    private void botaoFechar(String nome) {
        botao(nome, new View.OnClickListener() {
            @Override public void onClick(View v) { finish(); }
        });
    }
}
