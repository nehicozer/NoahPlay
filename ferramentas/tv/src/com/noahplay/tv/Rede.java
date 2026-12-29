// ============================================================
//  NOAH PLAY - o PC esta acordado? Se nao, chama
// ============================================================
package com.noahplay.tv;

import java.io.IOException;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.Socket;

final class Rede {
    static final int SUNSHINE = 47989;

    static boolean responde(String ip, int porta, int espera) {
        Socket s = new Socket();
        try {
            s.connect(new InetSocketAddress(ip, porta), espera);
            return true;
        } catch (IOException semResposta) {
            return false;
        } finally {
            try { s.close(); } catch (IOException tanto_faz) { }
        }
    }

    // Wake-on-LAN: 6 bytes FF e o endereco da placa de rede 16 vezes
    static byte[] pacote(String mac) {
        String[] partes = mac.split(":");
        if (partes.length != 6) throw new IllegalArgumentException(mac);
        byte[] b = new byte[6 + 16 * 6];
        for (int i = 0; i < 6; i++) b[i] = (byte) 0xff;
        for (int i = 6; i < b.length; i++) b[i] = (byte) Integer.parseInt(partes[i % 6], 16);
        return b;
    }

    static void acordar(String ip, String mac) {
        try {
            byte[] b = pacote(mac);
            DatagramSocket s = new DatagramSocket();
            try {
                s.setBroadcast(true);
                for (String destino : new String[] { "255.255.255.255", ip.substring(0, ip.lastIndexOf('.') + 1) + "255" })
                    s.send(new DatagramPacket(b, b.length, InetAddress.getByName(destino), 9));
            } finally { s.close(); }
        } catch (IOException sem_rede) {
            // a proxima tentativa vem em seguida
        } catch (IllegalArgumentException endereco_estranho) { }
    }

    private Rede() { }
}
