// ============================================================
//  NOAH PLAY - guarda na TV quais sao os PCs
//  O Noah manda isto pela rede toda vez que abre, entao endereco novo
//  do roteador se acerta sozinho. Com mais de um PC em casa, todos ficam.
// ============================================================
package com.noahplay.tv;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

public class Guardar extends BroadcastReceiver {
    @Override
    public void onReceive(Context c, Intent i) {
        if (i.getStringExtra("ip") != null)
            Moonlight.lembrar(c, i.getStringExtra("nome"), i.getStringExtra("pc"), i.getStringExtra("jogo"),
                    i.getStringExtra("ip"), i.getStringExtra("mac"));
        setResultData("guardado");
    }
}
