// ============================================================
//  NOAH PLAY - o caminho para o Moonlight e o que o PC contou
// ============================================================
package com.noahplay.tv;

import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;

final class Moonlight {
    private static final String PACOTE = "com.limelight";

    static SharedPreferences guardado(Context c) { return c.getSharedPreferences("pc", Context.MODE_PRIVATE); }

    // Com o PC e o numero do Noah, comeca a transmissao; sem eles, abre a lista de computadores.
    static Intent abrir(Context c, String pc, String jogo) {
        Intent i;
        if (pc != null && jogo != null) {
            // atalho do proprio Moonlight
            i = new Intent(Intent.ACTION_VIEW);
            i.setClassName(PACOTE, PACOTE + ".ShortcutTrampoline");
            i.putExtra("UUID", pc);
            i.putExtra("AppId", jogo);
            i.putExtra("AppName", "Noah Play");
            return i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TASK);
        }
        i = c.getPackageManager().getLeanbackLaunchIntentForPackage(PACOTE);
        if (i == null) i = c.getPackageManager().getLaunchIntentForPackage(PACOTE);
        if (i == null) throw new IllegalStateException("Moonlight ausente");
        return i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
    }

    private Moonlight() { }
}
