// Confere se um pedido veio mesmo da Alexa (exigencia da Amazon para skills em servidor proprio):
// https://developer.amazon.com/docs/alexa/custom-skills/host-a-custom-skill-as-a-web-service.html
import forge from "npm:node-forge@1.4.5";
import { Buffer } from "node:buffer";
import { createHash, createVerify } from "node:crypto";

const TOLERANCIA = 150_000;

// As raizes em que confiamos, so as da Amazon: sha256 da chave publica. A Alexa manda a raiz junto na corrente.
export const RAIZES = [
  "2b071c59a0a0ae76b0eadb2bad23bad4580b69c3601b630c2eaf0613afa83f92", // Starfield Services Root Certificate Authority - G2
  "fbe3018031f9586bcbf41727e417b7d1c45c2f47f93be372a17b96b50757d5a2", // Amazon Root CA 1
  "7f4296fc5b6a4e3b35d3c369623e364ab1af381d8fa7121533c9d6c633ea2461", // Amazon Root CA 2
];

export function enderecoValido(url: string): boolean {
  let u: URL;
  try { u = new URL(url); } catch { return false; }
  return u.protocol === "https:" && u.hostname === "s3.amazonaws.com" && u.port === "" &&
    u.username === "" && u.pathname.startsWith("/echo.api/");
}

export function resumoDaChave(c: forge.pki.Certificate): string {
  const der = forge.asn1.toDer(forge.pki.publicKeyToAsn1(c.publicKey)).getBytes();
  return createHash("sha256").update(Buffer.from(der, "binary")).digest("hex");
}

// Lanca erro se a corrente nao for da Alexa, estiver vencida ou nao chegar a uma raiz conhecida.
export function conferirCertificado(pem: string, raizes = RAIZES, agora = new Date()): void {
  const corrente = (pem.match(/-----BEGIN CERTIFICATE-----[\s\S]+?-----END CERTIFICATE-----/g) ?? [])
    .map((c) => forge.pki.certificateFromPem(c));
  if (corrente.length === 0) throw new Error("sem certificado");
  const nomes = corrente[0].getExtension("subjectAltName") as { altNames?: { value: string }[] } | null;
  if (!nomes?.altNames?.some((n) => n.value === "echo-api.amazon.com")) throw new Error("certificado de outro dono");
  const assinou = (pai: forge.pki.Certificate, filho: forge.pki.Certificate) => {
    try { return filho.isIssuer(pai) && pai.verify(filho); } catch { return false; }
  };
  for (let i = 0; i < corrente.length; i++) {
    const c = corrente[i];
    if (agora < c.validity.notBefore || agora > c.validity.notAfter) throw new Error("certificado vencido");
    if (i > 0 && raizes.includes(resumoDaChave(c))) return; // cada elo ate aqui ja foi conferido
    const pai = corrente[i + 1];
    const ca = pai?.getExtension("basicConstraints") as { cA?: boolean } | null;
    if (!pai || !ca?.cA || !assinou(pai, c)) break;
  }
  throw new Error("certificado sem raiz conhecida");
}

export function conferirCorpo(pem: string, assinatura: string, corpo: Uint8Array): boolean {
  const v = createVerify("RSA-SHA256");
  v.update(corpo);
  // o primeiro certificado do arquivo e o que assina
  const chave = forge.pki.publicKeyToPem(forge.pki.certificateFromPem(pem).publicKey);
  return v.verify(chave, Buffer.from(assinatura, "base64"));
}

export function horarioValido(texto: unknown, agora = Date.now()): boolean {
  const t = Date.parse(String(texto));
  return Number.isFinite(t) && Math.abs(agora - t) <= TOLERANCIA;
}

const guardados = new Map<string, string>();

export async function conferirPedido(cabecalhos: Headers, corpo: Uint8Array): Promise<void> {
  const url = cabecalhos.get("SignatureCertChainUrl") ?? "", assinatura = cabecalhos.get("Signature-256") ?? "";
  if (!enderecoValido(url) || !assinatura) throw new Error("sem assinatura da Alexa");
  let pem = guardados.get(url);
  if (!pem) {
    const r = await fetch(url, { redirect: "error", signal: AbortSignal.timeout(3000) });
    if (!r.ok) throw new Error("certificado indisponivel: " + r.status);
    pem = await r.text();
  }
  conferirCertificado(pem); // sempre: um certificado guardado tambem vence
  if (guardados.size > 20) guardados.clear();
  guardados.set(url, pem);
  if (!conferirCorpo(pem, assinatura, corpo)) throw new Error("assinatura nao confere");
}
