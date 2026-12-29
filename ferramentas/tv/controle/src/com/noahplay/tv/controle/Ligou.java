// ============================================================
//  NOAH PLAY - um controle de videogame ligou no Fire TV
//  Chama a tela Abrir do Noah, que conta 5 segundos e da para cancelar.
//  Nao faz nada com controle remoto, fone ou no meio de uma transmissao.
// ============================================================
package com.noahplay.tv.controle;

import android.app.usage.UsageEvents;
import android.app.usage.UsageStatsManager;
import android.bluetooth.BluetoothClass;
import android.bluetooth.BluetoothDevice;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.os.PowerManager;
import android.view.InputDevice;

public class Ligou extends BroadcastReceiver {
    private static final int ESPERA = 8000;

    @Override
    public void onReceive(final Context c, Intent i) {
        if (!BluetoothDevice.ACTION_ACL_CONNECTED.equals(i.getAction())) return;
        final BluetoothDevice aparelho = i.getParcelableExtra(BluetoothDevice.EXTRA_DEVICE);
        if (aparelho == null) return;
        final PendingResult fim = goAsync();
        new Thread() {
            @Override public void run() {
                try {
                    // o sistema leva alguns segundos para reconhecer o controle
                    for (int t = 0; t < ESPERA; t += 500) {
                        if (ehControle(aparelho)) { abrir(c); return; }
                        Thread.sleep(500);
                    }
                } catch (InterruptedException parou) {
                } finally { fim.finish(); }
            }
        }.start();
    }

    // Precisa ser o aparelho que acabou de ligar: um fone ligando com o controle ja em uso nao conta.
    static boolean ehControle(BluetoothDevice aparelho) {
        BluetoothClass classe = aparelho.getBluetoothClass();
        // periferico (0x0500) do tipo joystick (0x04) ou gamepad (0x08)
        int tipo = classe == null ? 0 : classe.getDeviceClass();
        boolean classeDeControle = tipo == 0x0504 || tipo == 0x0508;
        String nome = aparelho.getName();
        for (int id : InputDevice.getDeviceIds()) {
            InputDevice d = InputDevice.getDevice(id);
            if (d == null || d.isVirtual()) continue;
            int f = d.getSources();
            boolean gamepad = (f & InputDevice.SOURCE_GAMEPAD) == InputDevice.SOURCE_GAMEPAD
                    && (f & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK;
            if (gamepad && (classeDeControle || (nome != null && d.getName() != null && d.getName().startsWith(nome)))) return true;
        }
        return false;
    }

    private static void abrir(Context c) {
        String frente = telaDaFrente(c);
        // sem saber o que esta na tela, melhor nao arriscar atrapalhar um jogo
        if (frente == null || frente.startsWith("com.limelight/com.limelight.Game") || frente.startsWith("com.noahplay.tv/")) return;
        PowerManager energia = (PowerManager) c.getSystemService(Context.POWER_SERVICE);
        PowerManager.WakeLock tela = energia.newWakeLock(
                PowerManager.SCREEN_BRIGHT_WAKE_LOCK | PowerManager.ACQUIRE_CAUSES_WAKEUP, "noah:controle");
        tela.acquire(10000);
        c.startActivity(new Intent().setClassName("com.noahplay.tv", "com.noahplay.tv.Abrir")
                .putExtra("controle", true).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
    }

    // "pacote/tela" que esta na frente, "" quando nenhuma, null sem permissao para saber
    static String telaDaFrente(Context c) {
        UsageStatsManager uso = (UsageStatsManager) c.getSystemService("usagestats");
        long agora = System.currentTimeMillis();
        UsageEvents eventos = uso == null ? null : uso.queryEvents(agora - 24 * 3600 * 1000L, agora + 1000);
        if (eventos == null) return null;
        String frente = null;
        UsageEvents.Event e = new UsageEvents.Event();
        while (eventos.hasNextEvent()) {
            eventos.getNextEvent(e);
            String tela = e.getPackageName() + "/" + e.getClassName();
            if (e.getEventType() == UsageEvents.Event.MOVE_TO_FOREGROUND) frente = tela;
            else if (e.getEventType() == UsageEvents.Event.MOVE_TO_BACKGROUND && (frente == null || tela.equals(frente))) frente = "";
        }
        return frente;
    }
}
