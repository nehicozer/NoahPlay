// ============================================================
//  NOAH PLAY - do Fire TV direto para o Noah do PC
//  Aberto pelo icone da tela inicial, comeca na hora. Aberto porque um
//  controle ligou (extra "controle"), conta 5 segundos e da para cancelar.
//  Se o PC estiver suspenso, acorda e espera.
// ============================================================
package com.noahplay.tv;

import android.content.Intent;
import android.os.Bundle;
import android.os.Handler;
import android.os.PowerManager;
import android.view.View;
import android.view.WindowManager;

import java.util.ArrayList;
import java.util.List;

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

    // Um PC so: vai direto. Mais de um: se so um estiver ligado, vai nele; senao pergunta.
    private void procurar() {
        final List<Moonlight.Computador> lista = Moonlight.computadores(this);
        if (lista.isEmpty()) { ir(null); return; } // o Moonlight procura do jeito dele
        if (lista.size() == 1) { chamar(lista.get(0)); return; }
        final int esta = ++tentativa;
        botoes.removeAllViews();
        escrever("Noah Play", "Procurando os computadores...");
        new Thread() {
            @Override public void run() {
                final List<Moonlight.Computador> ligados = new ArrayList<Moonlight.Computador>();
                for (Moonlight.Computador x : lista)
                    if (x.ip != null && Rede.responde(x.ip, Rede.SUNSHINE, 800)) ligados.add(x);
                avisar(esta, new Runnable() {
                    @Override public void run() {
                        if (ligados.size() == 1) chamar(ligados.get(0));
                        else escolher(lista);
                    }
                });
            }
        }.start();
    }

    private void escolher(List<Moonlight.Computador> lista) {
        botoes.removeAllViews();
        escrever("Qual computador?", "Escolha onde quer jogar.");
        for (final Moonlight.Computador x : lista) {
            String nome = x.nome != null ? x.nome : "PC " + x.ip.substring(x.ip.lastIndexOf('.') + 1);
            botao(nome, new View.OnClickListener() {
                @Override public void onClick(View v) { chamar(x); }
            });
        }
    }

    private void chamar(final Moonlight.Computador pc) {
        final String ip = pc.ip, mac = pc.mac;
        if (ip == null) { ir(pc); return; }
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
                    @Override public void run() { if (pronto) ir(pc); else semPc(pc); }
                });
            }
        }.start();
    }

    private void avisar(final int daTentativa, final Runnable acao) {
        relogio.post(new Runnable() {
            @Override public void run() { if (daTentativa == tentativa) acao.run(); }
        });
    }

    private void ir(Moonlight.Computador pc) {
        try {
            startActivity(Moonlight.abrir(this, pc == null ? null : pc.pc, pc == null ? null : pc.jogo));
            finish();
        } catch (RuntimeException semMoonlight) {
            botoes.removeAllViews();
            escrever("Falta o Moonlight", "Não consegui abrir o Moonlight neste aparelho.");
            botaoFechar("Fechar");
        }
    }

    private void semPc(final Moonlight.Computador pc) {
        botoes.removeAllViews();
        escrever("O PC não respondeu", "Veja se ele está ligado e na mesma rede da TV.");
        botao("Tentar de novo", new View.OnClickListener() {
            @Override public void onClick(View v) { procurar(); }
        });
        botao("Abrir o Moonlight", new View.OnClickListener() {
            @Override public void onClick(View v) { ir(pc); }
        });
    }

    private void botaoFechar(String nome) {
        botao(nome, new View.OnClickListener() {
            @Override public void onClick(View v) { finish(); }
        });
    }
}
