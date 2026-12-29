package com.noahplay.tv.controle;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

public class Acordar extends BroadcastReceiver {
    @Override
    public void onReceive(Context c, Intent i) { setResultData(Ligou.telaDaFrente(c) == null ? "sem permissao" : "pronto"); }
}
