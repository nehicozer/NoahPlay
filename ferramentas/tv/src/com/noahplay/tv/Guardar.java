// ============================================================
//  NOAH PLAY - guarda na TV qual e o PC
//  O Noah manda isto pela rede toda vez que abre, entao endereco novo
//  do roteador se acerta sozinho.
// ============================================================
package com.noahplay.tv;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;

public class Guardar extends BroadcastReceiver {
    @Override
    public void onReceive(Context c, Intent i) {
        SharedPreferences.Editor e = Moonlight.guardado(c).edit();
        for (String nome : new String[] { "pc", "jogo", "ip", "mac" })
            if (i.getStringExtra(nome) != null) e.putString(nome, i.getStringExtra(nome));
        e.commit();
        setResultData("guardado");
    }
}
