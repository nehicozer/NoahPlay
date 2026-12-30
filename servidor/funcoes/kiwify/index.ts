// NOAH PLUS: a Kiwify avisa esta funcao de cada venda, renovacao, atraso,
// cancelamento e reembolso. Aqui a chave e criada, renovada ou travada e
// enviada por e-mail. So vale aviso assinado com o token do webhook.
// Segredos (painel do Supabase > Edge Functions > Secrets):
//   KIWIFY_TOKEN        token do webhook criado na Kiwify
//   GMAIL_SENHA_APP     senha de app do noahuub@gmail.com
import { createClient } from "npm:@supabase/supabase-js@2";
import nodemailer from "npm:nodemailer@6";

const db = createClient(Deno.env.get("SUPABASE_URL")!, Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!);
const REMETENTE = "noahuub@gmail.com";
const DIA = 86400_000;

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

async function assinaturaConfere(corpo: string, recebida: string, token: string) {
  const k = await crypto.subtle.importKey("raw", new TextEncoder().encode(token), { name: "HMAC", hash: "SHA-1" }, false, ["sign"]);
  const certa = [...new Uint8Array(await crypto.subtle.sign("HMAC", k, new TextEncoder().encode(corpo)))].map((b) => b.toString(16).padStart(2, "0")).join("");
  if (recebida.length !== certa.length) return false;
  let dif = 0;
  for (let i = 0; i < certa.length; i++) dif |= certa.charCodeAt(i) ^ recebida.charCodeAt(i);
  return dif === 0;
}

function novaChave() {
  const letras = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // sem 0/O e 1/I
  const s = [...crypto.getRandomValues(new Uint8Array(16))].map((b) => letras[b % 32]).join("");
  return `NOAH-${s.slice(0, 4)}-${s.slice(4, 8)}-${s.slice(8, 12)}-${s.slice(12)}`;
}

async function enviarChave(email: string, chave: string) {
  const senha = Deno.env.get("GMAIL_SENHA_APP");
  if (!senha || !email) return false;
  try {
    const carteiro = nodemailer.createTransport({ host: "smtp.gmail.com", port: 465, secure: true, auth: { user: REMETENTE, pass: senha.replace(/\s/g, "") } });
    await carteiro.sendMail({
      from: `"Noah Play" <${REMETENTE}>`, to: email, subject: "Sua chave do Noah Plus",
      text: `Obrigado por assinar o Noah Plus!\n\nSua chave: ${chave}\n\nComo ativar:\n1. Abra o Noah Play.\n2. Vá em Configurações > Plus.\n3. Escolha "Digitar minha chave" e cole a chave.\n\nA chave vale em um computador por vez.\n\nVocê pode cancelar quando quiser. Nos primeiros 7 dias, o dinheiro volta inteiro.\nDúvidas: responda este e-mail.`,
    });
    return true;
  } catch (e) {
    console.error("e-mail da chave", e);
    return false;
  }
}

// a Kiwify manda datas como texto; a primeira que der para ler vale
function data(...valores: unknown[]) {
  for (const v of valores) {
    const t = typeof v === "string" && v ? Date.parse(v) : NaN;
    if (!Number.isNaN(t)) return t;
  }
  return 0;
}

Deno.serve(async (req) => {
  if (req.method !== "POST") return json({ erro: "metodo" }, 405);
  const token = Deno.env.get("KIWIFY_TOKEN");
  if (!token) return json({ erro: "falta o token da Kiwify" }, 503);
  const corpo = await req.text();
  if (corpo.length > 100_000) return json({ erro: "grande" }, 413);
  if (!(await assinaturaConfere(corpo, new URL(req.url).searchParams.get("signature") ?? "", token.trim()))) return json({ erro: "assinatura" }, 401);

  // deno-lint-ignore no-explicit-any
  let a: any;
  try { a = JSON.parse(corpo); } catch { return json({ erro: "pedido" }, 400); }
  a = a.order ?? a;
  const evento = String(a.webhook_event_type || a.order_status || "");
  const pedido = String(a.order_id || "");
  const id = String(a.subscription_id || a.Subscription?.id || pedido);
  const email = String(a.Customer?.email || "").trim().toLowerCase();
  const nome = String(a.Customer?.full_name || "");
  console.log("kiwify", evento, pedido); // sem dados da pessoa no registro
  if (!id) return json({ ok: true, ignorado: true });

  const { data: l, error } = await db.from("licencas").select("*").eq("assinatura", id).maybeSingle();
  if (error) return json({ erro: "servidor" }, 500); // a Kiwify tenta de novo

  const pago = ["order_approved", "paid", "subscription_renewed"].includes(evento);
  if (pago) {
    const s = a.Subscription ?? {};
    const anual = /year|annual|anual/i.test(String(s.plan?.frequency ?? ""));
    const ate = data(s.customer_access?.access_until, s.next_payment) || Date.now() + (anual ? 366 : 32) * DIA;
    const linha = { estado: "ativa", vale_ate: new Date(ate).toISOString(), email: email || l?.email || "", nome: nome || l?.nome || "" };
    let chave = l?.chave;
    if (l) {
      if (l.estado === "reembolsada" && evento !== "subscription_renewed") return json({ ok: true }); // aviso repetido
      if ((await db.from("licencas").update(linha).eq("chave", chave)).error) return json({ erro: "servidor" }, 500);
    } else {
      chave = novaChave();
      if ((await db.from("licencas").insert({ chave, assinatura: id, ...linha })).error) return json({ erro: "servidor" }, 500);
    }
    if (!l?.email_enviado && (await enviarChave(linha.email, chave))) await db.from("licencas").update({ email_enviado: true }).eq("chave", chave);
  } else if (l) {
    const muda =
      evento === "order_refunded" || evento === "refunded" || evento === "chargeback" || evento === "chargedback"
        ? { estado: "reembolsada", vale_ate: new Date().toISOString() } // trava ja
        : evento === "subscription_canceled" ? { estado: "cancelada" }  // usa ate o fim do que pagou
        : evento === "subscription_late" ? { estado: "atrasada" }
        : null;
    if (muda && (await db.from("licencas").update(muda).eq("chave", l.chave)).error) return json({ erro: "servidor" }, 500);
  }
  return json({ ok: true });
});
