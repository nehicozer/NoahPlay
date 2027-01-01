// NOAH PLUS: o Noah conversa com esta funcao para ativar, conferir e soltar a chave
// e para comecar o teste de 7 dias. A resposta vem assinada, para o Noah poder
// confiar nela sem internet por alguns dias.
import { createClient } from "npm:@supabase/supabase-js@2";

const db = createClient(Deno.env.get("SUPABASE_URL")!, Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!);
const DIA = 86400_000, SEM_NET = 15 * DIA, TOLERANCIA = 3 * DIA, TESTE = 7 * DIA, TROCA = 30 * DIA;
const RSA = { name: "RSASSA-PKCS1-v1_5", modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]), hash: "SHA-256" };

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
const b64 = (b: ArrayBuffer) => btoa(String.fromCharCode(...new Uint8Array(b)));

// A chave que assina nasce aqui dentro na primeira vez e nunca sai do banco.
async function chaveDeAssinar(): Promise<JsonWebKey> {
  const ler = async () => (await db.from("segredos").select("valor").eq("nome", "assinatura").maybeSingle()).data;
  let row = await ler();
  if (!row) {
    const par = await crypto.subtle.generateKey(RSA, true, ["sign", "verify"]);
    const jwk = await crypto.subtle.exportKey("jwk", par.privateKey);
    await db.from("segredos").upsert({ nome: "assinatura", valor: JSON.stringify(jwk) }, { onConflict: "nome", ignoreDuplicates: true });
    row = await ler();
  }
  return JSON.parse(row!.valor);
}

async function assinar(pc: string, tipo: "plus" | "teste", ate: number) {
  const texto = `v1|${pc}|${tipo}|${Math.floor(ate / 1000)}`;
  const chave = await crypto.subtle.importKey("jwk", await chaveDeAssinar(), RSA, false, ["sign"]);
  const sig = await crypto.subtle.sign(RSA.name, chave, new TextEncoder().encode(texto));
  return `${texto}|${b64(sig)}`;
}

Deno.serve(async (req) => {
  if (req.method !== "POST") return json({ erro: "metodo" }, 405);
  let pedido: { acao?: string; chave?: string; pc?: string; email?: string };
  try { pedido = await req.json(); } catch { return json({ erro: "pedido" }, 400); }
  const acao = String(pedido.acao ?? "");

  if (acao === "publica") { const k = await chaveDeAssinar(); return json({ n: k.n, e: k.e }); }

  const pc = String(pedido.pc ?? "");
  if (!/^[0-9a-f]{32}$/.test(pc)) return json({ erro: "pedido" }, 400);
  const agora = Date.now();

  if (acao === "teste") {
    let { data: t } = await db.from("testes").select("inicio").eq("pc", pc).maybeSingle();
    if (!t) {
      const { count } = await db.from("testes").select("pc", { count: "exact", head: true }).gt("inicio", new Date(agora - DIA).toISOString());
      if ((count ?? 0) >= 300) return json({ erro: "cheio" }, 429); // freio contra abuso
      await db.from("testes").upsert({ pc }, { onConflict: "pc", ignoreDuplicates: true });
      t = (await db.from("testes").select("inicio").eq("pc", pc).single()).data;
    }
    const fim = new Date(t!.inicio).getTime() + TESTE;
    if (fim <= agora) return json({ erro: "teste_acabou" });
    return json({ token: await assinar(pc, "teste", fim) });
  }

  // Sem a chave em maos: o e-mail da compra ativa uma chave que ainda nao foi usada
  // (ou que ja era deste computador). Mudar de computador continua pedindo a chave.
  if (acao === "email") {
    const email = String(pedido.email ?? "").trim().toLowerCase();
    if (!/^[^@\s]+@[^@\s]+$/.test(email) || email.length > 80) return json({ erro: "email_nao_achado" });
    const { data: todas, error } = await db.from("licencas").select("*").eq("email", email);
    if (error) return json({ erro: "servidor" }, 500);
    const valem = (todas ?? []).filter((x) => x.estado !== "reembolsada" && (!x.vale_ate || new Date(x.vale_ate).getTime() + TOLERANCIA > agora));
    if (!valem.length) return json({ erro: "email_nao_achado" });
    const l = valem.find((x) => x.ultimo_pc === pc) ?? valem.find((x) => !x.ultimo_pc);
    if (!l) return json({ erro: "email_usado" });
    let muda = db.from("licencas").update({ pc, ultimo_pc: pc }).eq("chave", l.chave);
    muda = l.ultimo_pc ? muda.eq("ultimo_pc", pc) : muda.is("ultimo_pc", null); // ninguem passa na frente
    const { data: ok } = await muda.select("chave");
    if (!ok?.length) return json({ erro: "servidor" }, 409);
    const fim = l.vale_ate ? new Date(l.vale_ate).getTime() + TOLERANCIA : agora + SEM_NET;
    return json({ chave: l.chave, token: await assinar(pc, "plus", Math.min(agora + SEM_NET, fim)) });
  }

  const chave = String(pedido.chave ?? "").toUpperCase().replace(/[^A-Z0-9-]/g, "");
  if (chave.length < 10 || chave.length > 40) return json({ erro: "chave_errada" });
  const { data: l, error } = await db.from("licencas").select("*").eq("chave", chave).maybeSingle();
  if (error) return json({ erro: "servidor" }, 500);
  if (!l) return json({ erro: "chave_errada" });

  if (acao === "soltar") {
    if (l.pc === pc) await db.from("licencas").update({ pc: null }).eq("chave", chave);
    return json({ ok: true });
  }

  const fim = l.vale_ate ? new Date(l.vale_ate).getTime() + TOLERANCIA : agora + SEM_NET;
  if (l.estado === "reembolsada" || fim <= agora) return json({ erro: "vencida" });

  if (l.pc !== pc) {
    if (acao === "conferir") return json({ erro: "outro_pc" });
    if (acao !== "ativar" && acao !== "trocar") return json({ erro: "pedido" }, 400);
    // computador diferente do ultimo: no maximo uma troca a cada 30 dias
    const anterior = l.pc ?? l.ultimo_pc;
    if (anterior && anterior !== pc) {
      const libera = l.trocou_em ? new Date(l.trocou_em).getTime() + TROCA : 0;
      if (libera > agora) return json({ erro: "troca_cedo", dias: Math.ceil((libera - agora) / DIA) });
      if (l.pc && acao !== "trocar") return json({ erro: "em_uso" });
    }
    // so grava se ninguem mudou a chave enquanto isso
    let muda = db.from("licencas").update({ pc, ultimo_pc: pc, ...(anterior && anterior !== pc ? { trocou_em: new Date(agora).toISOString() } : {}) }).eq("chave", chave);
    muda = l.pc ? muda.eq("pc", l.pc) : muda.is("pc", null);
    const { data: ok } = await muda.select("chave");
    if (!ok?.length) return json({ erro: "servidor" }, 409);
  }
  return json({ token: await assinar(pc, "plus", Math.min(agora + SEM_NET, fim)) });
});
