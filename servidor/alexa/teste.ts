// deno test -A servidor/alexa/teste.ts   (nao fala com o servidor de verdade)
import { conferirCertificado, conferirCorpo, enderecoValido, horarioValido, resumoDaChave } from "./assinatura.ts";
import { responder } from "./conversa.ts";
import forge from "npm:node-forge@1.4.5";

const certo = (ok: unknown, nome: string) => { if (!ok) throw new Error("falhou: " + nome); };
const recusa = (f: () => void) => { try { f(); return false; } catch { return true; } };

function certificado(nome: string, chaves: forge.pki.rsa.KeyPair, pai?: { c: forge.pki.Certificate; k: forge.pki.rsa.KeyPair }, ca = false, fim = 3600e3) {
  const c = forge.pki.createCertificate();
  c.publicKey = chaves.publicKey;
  c.serialNumber = "01";
  c.validity.notBefore = new Date(Date.now() - 7200e3);
  c.validity.notAfter = new Date(Date.now() + fim);
  c.setSubject([{ name: "commonName", value: nome }]);
  c.setIssuer(pai ? pai.c.subject.attributes : c.subject.attributes);
  c.setExtensions([{ name: "basicConstraints", cA: ca }, { name: "subjectAltName", altNames: [{ type: 2, value: nome }] }]);
  c.sign(pai ? pai.k.privateKey : chaves.privateKey, forge.md.sha256.create());
  return c;
}
const par = () => forge.pki.rsa.generateKeyPair(2048);

Deno.test("assinatura da Alexa", () => {
  const kr = par(), ki = par(), kf = par(), kx = par();
  const raiz = certificado("raiz", kr, undefined, true), meio = certificado("meio", ki, { c: raiz, k: kr }, true);
  const folha = certificado("echo-api.amazon.com", kf, { c: meio, k: ki });
  const pem = (...c: forge.pki.Certificate[]) => c.map((x) => forge.pki.certificateToPem(x)).join("");
  const raizes = [resumoDaChave(raiz)];
  conferirCertificado(pem(folha, meio, raiz), raizes);
  certo(recusa(() => conferirCertificado(pem(folha, raiz), raizes)), "sem o do meio");
  certo(recusa(() => conferirCertificado(pem(folha, meio, raiz))), "raiz que nao e da Amazon");
  certo(recusa(() => conferirCertificado(pem(certificado("outro.com", kf, { c: meio, k: ki }), meio, raiz), raizes)), "outro dono");
  certo(recusa(() => conferirCertificado(pem(folha, raiz, meio), raizes)), "raiz verdadeira solta na corrente");
  certo(recusa(() => conferirCertificado(pem(certificado("echo-api.amazon.com", kf, { c: meio, k: ki }, false, -1000), meio, raiz), raizes)), "vencido");
  certo(recusa(() => conferirCertificado(pem(certificado("echo-api.amazon.com", kf, { c: meio, k: kx }), meio, raiz), raizes)), "assinado por outro");
  const falsoMeio = certificado("meio", kx, { c: raiz, k: kr }, false);
  certo(recusa(() => conferirCertificado(pem(certificado("echo-api.amazon.com", kf, { c: falsoMeio, k: kx }), falsoMeio, raiz), raizes)), "intermediario que nao pode assinar");

  const corpo = new TextEncoder().encode('{"a":"é"}');
  const md = forge.md.sha256.create();
  md.update(String.fromCharCode(...corpo));
  const ass = btoa(kf.privateKey.sign(md));
  certo(conferirCorpo(pem(folha, meio), ass, corpo), "corpo certo");
  certo(!conferirCorpo(pem(folha, meio), ass, new TextEncoder().encode('{"a":"e"}')), "corpo mudado");
});

Deno.test("endereco e horario", () => {
  certo(enderecoValido("https://s3.amazonaws.com/echo.api/x.pem"), "certo");
  certo(enderecoValido("https://s3.amazonaws.com:443/echo.api/../echo.api/x.pem"), "porta 443");
  for (const u of ["http://s3.amazonaws.com/echo.api/x", "https://outro.com/echo.api/x", "https://s3.amazonaws.com/EcHo.aPi/x",
    "https://s3.amazonaws.com/echo.api/../ruim/x", "https://s3.amazonaws.com:563/echo.api/x", ""]) certo(!enderecoValido(u), u);
  certo(horarioValido(new Date().toISOString()), "agora");
  certo(!horarioValido(new Date(Date.now() - 151e3).toISOString()) && !horarioValido(undefined), "velho");
});

Deno.test("conversa", async () => {
  const chamadas: unknown[] = [];
  const banco = (r: Record<string, unknown>) => (f: string, d: Record<string, unknown>) => { chamadas.push([f, d]); return Promise.resolve(r[f]); };
  const dizer = async (request: unknown, r: Record<string, unknown>) => {
    const s = await responder({ request }, "eu", banco(r), 600);
    return { texto: s.response.outputSpeech?.ssml ?? "", fim: s.response.shouldEndSession };
  };
  const intent = (name: string, slots = {}) => ({ type: "IntentRequest", intent: { name, slots } });
  const jogo = intent("AbrirJogoIntent", { jogo: { value: "fc 26" } });
  const fila = { estado: "ok", pedido: 7 };
  let r = await dizer(jogo, { voz_pedir: fila, voz_situacao: { resposta: "ok", titulo: "Tom & Jerry" } });
  certo(r.texto.includes("Certo, chamando Tom &#38; Jerry") && r.fim, "abrir jogo");
  r = await dizer(jogo, { voz_pedir: fila, voz_situacao: { resposta: "nao_achei" } });
  certo(r.texto.includes("Não achei fc 26") && !r.fim, "jogo que nao existe");
  r = await dizer(jogo, { voz_pedir: fila, voz_situacao: { resposta: null } });
  certo(r.texto.includes("não respondeu a tempo"), "PC mudo");
  r = await dizer(jogo, { voz_pedir: { estado: "desligado" } });
  certo(r.texto.includes("PC não está respondendo"), "PC desligado");
  r = await dizer({ type: "LaunchRequest" }, { voz_pedir: { estado: "sem_pc" } });
  certo(r.texto.includes("código") && !r.fim, "sem parear");
  r = await dizer(intent("CodigoIntent", { codigo: { value: "482913" } }), { voz_parear: "ok" });
  certo(r.texto.includes("Pronto"), "parear");
  certo(JSON.stringify(chamadas.at(-1)) === '["voz_parear",{"alexa":"eu","codigo":"482913"}]', "codigo enviado");
  r = await dizer(intent("CodigoIntent", { codigo: { value: "12" } }), {});
  certo(r.texto.includes("seis números"), "codigo curto");
  r = await dizer(intent("AMAZON.StopIntent"), {});
  certo(r.fim, "parar");
});
