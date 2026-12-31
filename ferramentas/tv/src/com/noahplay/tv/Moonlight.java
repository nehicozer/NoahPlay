// ============================================================
//  NOAH PLAY - o caminho para o Moonlight e o que o PC contou
// ============================================================
package com.noahplay.tv;

import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;

final class Moonlight {
    private static final String PACOTE = "com.limelight";

    static SharedPreferences guardado(Context c) { return c.getSharedPreferences("pc", Context.MODE_PRIVATE); }

    // Um computador que ja abriu o Noah nesta casa. Sem "pc" e "jogo", o Moonlight
    // ainda nao pode comecar sozinho: abre a lista, para a pessoa escolher e parear.
    static final class Computador {
        String id, nome, pc, jogo, ip, mac;
    }

    private static final int MAXIMO = 4;

    // o mais recente primeiro
    static List<Computador> computadores(Context c) {
        List<Computador> lista = new ArrayList<Computador>();
        SharedPreferences g = guardado(c);
        try {
            JSONArray a = new JSONArray(g.getString("lista", "[]"));
            for (int i = 0; i < a.length(); i++) {
                JSONObject o = a.getJSONObject(i);
                Computador x = new Computador();
                x.id = o.optString("id", null);
                x.nome = o.optString("nome", null);
                x.pc = o.optString("pc", null);
                x.jogo = o.optString("jogo", null);
                x.ip = o.optString("ip", null);
                x.mac = o.optString("mac", null);
                lista.add(x);
            }
        } catch (JSONException estragada) { lista.clear(); }
        // guardado pela versao anterior, que so lembrava de um
        if (lista.isEmpty() && g.getString("ip", null) != null) {
            Computador x = new Computador();
            x.pc = g.getString("pc", null);
            x.jogo = g.getString("jogo", null);
            x.ip = g.getString("ip", null);
            x.mac = g.getString("mac", null);
            x.id = x.mac != null ? x.mac : x.ip;
            lista.add(x);
        }
        return lista;
    }

    // o PC se apresentou: entra na frente da lista, no lugar do que se sabia dele
    static void lembrar(Context c, String nome, String pc, String jogo, String ip, String mac) {
        Computador novo = new Computador();
        novo.id = mac != null ? mac : ip;
        novo.nome = nome;
        novo.pc = pc;
        novo.jogo = jogo;
        novo.ip = ip;
        novo.mac = mac;
        List<Computador> lista = computadores(c);
        for (int i = lista.size() - 1; i >= 0; i--) {
            Computador x = lista.get(i);
            if (!novo.id.equals(x.id) && !ip.equals(x.ip) && (pc == null || !pc.equals(x.pc))) continue;
            if (novo.nome == null) novo.nome = x.nome;
            lista.remove(i);
        }
        lista.add(0, novo);
        JSONArray a = new JSONArray();
        try {
            for (int i = 0; i < lista.size() && i < MAXIMO; i++) {
                Computador x = lista.get(i);
                a.put(new JSONObject().put("id", x.id).putOpt("nome", x.nome).putOpt("pc", x.pc)
                        .putOpt("jogo", x.jogo).putOpt("ip", x.ip).putOpt("mac", x.mac));
            }
        } catch (JSONException nunca) { return; }
        guardado(c).edit().putString("lista", a.toString()).commit();
    }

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
