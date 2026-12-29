// ============================================================
//  NOAH PLAY - a skill da Alexa (funcao "alexa" do Supabase)
//  Publicar com verify_jwt desligado: quem garante a origem e a assinatura
//  da Amazon e o numero da skill, em SKILL. Vazio, recusa tudo.
// ============================================================
import { conferirPedido, horarioValido } from "./assinatura.ts";
import { responder } from "./conversa.ts";

const SKILL: string = ""; // "amzn1.ask.skill...." do console da Amazon; nao e segredo
const SERVIDOR = Deno.env.get("SUPABASE_URL")!;
const CHAVE = secreta();

function secreta(): string {
  try {
    const nova = JSON.parse(Deno.env.get("SUPABASE_SECRET_KEYS") ?? "{}").default;
    if (nova) return nova;
  } catch { /* projeto so com a chave antiga */ }
  return Deno.env.get("SUPABASE_SERVICE_ROLE_KEY") ?? "";
}

async function banco(funcao: string, dados: Record<string, unknown>) {
  const cabecalhos: Record<string, string> = { apikey: CHAVE, "Content-Type": "application/json" };
  if (!CHAVE.startsWith("sb_")) cabecalhos.Authorization = "Bearer " + CHAVE; // a chave antiga e um JWT
  const r = await fetch(`${SERVIDOR}/rest/v1/rpc/${funcao}`, {
    method: "POST", headers: cabecalhos, body: JSON.stringify(dados), signal: AbortSignal.timeout(4000),
  });
  if (!r.ok) throw new Error(`${funcao}: ${r.status} ${await r.text()}`);
  return await r.json();
}

async function resumo(texto: string) {
  const b = new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(texto)));
  return Array.from(b, (x) => x.toString(16).padStart(2, "0")).join("");
}

Deno.serve(async (req) => {
  if (req.method !== "POST") return new Response(null, { status: 405 });
  let pedido, usuario: string;
  try {
    const corpo = new Uint8Array(await req.arrayBuffer());
    if (corpo.length > 100_000) throw new Error("pedido grande demais");
    await conferirPedido(req.headers, corpo);
    pedido = JSON.parse(new TextDecoder().decode(corpo));
    if (!horarioValido(pedido.request?.timestamp)) throw new Error("pedido velho");
    const sistema = pedido.context?.System;
    if (!SKILL || sistema?.application?.applicationId !== SKILL) throw new Error("outra skill");
    usuario = sistema.user.userId;
    if (!usuario) throw new Error("sem usuario");
  } catch (e) {
    console.warn("recusado:", (e as Error).message);
    return new Response(null, { status: 400 });
  }
  try {
    return Response.json(await responder(pedido, await resumo(usuario), banco));
  } catch (e) {
    console.error("falhou:", e);
    return Response.json({
      version: "1.0",
      response: { outputSpeech: { type: "PlainText", text: "O servidor do Noah não respondeu. Tente de novo daqui a pouco." }, shouldEndSession: true },
    });
  }
});
