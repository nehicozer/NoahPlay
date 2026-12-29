// O que a skill entende e o que a Alexa responde. As frases estao em ferramentas/alexa/modelo-pt-BR.json.
export type Banco = (funcao: string, dados: Record<string, unknown>) => Promise<any>;

// deno-lint-ignore no-explicit-any
type Pedido = any;

const PERGUNTA = "Qual jogo você quer abrir?";
const COMO_LIGAR = "Este Fire TV ainda não está ligado ao seu PC. No Noah, abra Configurações, Tela e TV, Voz pela Alexa. " +
  "Depois me diga: código, e os seis números que aparecerem.";
const AJUDA = "Você pode dizer: abre o Fortnite, ou qualquer outro jogo da sua biblioteca. " + PERGUNTA;

const escapar = (t: string) => t.replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);

// pergunta = a Alexa continua ouvindo
function falar(texto: string, pergunta = "") {
  return {
    version: "1.0",
    response: {
      outputSpeech: { type: "SSML", ssml: `<speak>${escapar(texto)}</speak>` },
      ...(pergunta ? { reprompt: { outputSpeech: { type: "PlainText", text: pergunta } } } : {}),
      shouldEndSession: !pergunta,
    },
  };
}

async function pedir(banco: Banco, alexa: string, acao: "abrir" | "jogo", jogo: string, espera: number) {
  const fila = await banco("voz_pedir", { alexa, acao, jogo });
  if (fila.estado !== "ok") return { estado: fila.estado as string, titulo: "" };
  const fim = Date.now() + espera; // a Alexa desiste em 8 segundos
  while (Date.now() < fim) {
    await new Promise((r) => setTimeout(r, 400));
    const s = await banco("voz_situacao", { alexa, pedido: fila.pedido });
    if (s?.resposta) return { estado: s.resposta as string, titulo: (s.titulo ?? "") as string };
  }
  return { estado: "sem_resposta", titulo: "" };
}

function problema(estado: string) {
  if (estado === "sem_pc") return falar(COMO_LIGAR, "Me diga: código, e os seis números.");
  if (estado === "desligado") return falar("O PC não está respondendo. Veja se ele está ligado e acordado.");
  return falar("Mandei o pedido, mas o PC não respondeu a tempo.");
}

export async function responder(pedido: Pedido, alexa: string, banco: Banco, espera = 5500) {
  const r = pedido.request;
  if (r.type === "LaunchRequest") {
    const p = await pedir(banco, alexa, "abrir", "", espera);
    return p.estado === "ok" ? falar("Abrindo o Noah Play. " + PERGUNTA, PERGUNTA) : problema(p.estado);
  }
  // deno-lint-ignore no-explicit-any
  if (r.type !== "IntentRequest") return { version: "1.0", response: {} as any }; // fim da conversa

  switch (r.intent.name) {
    case "AbrirJogoIntent": {
      const jogo = String(r.intent.slots?.jogo?.value ?? "").trim();
      if (!jogo) return falar(PERGUNTA, PERGUNTA);
      const p = await pedir(banco, alexa, "jogo", jogo, espera);
      if (p.estado === "ok") return falar(`Certo, chamando ${p.titulo}.`);
      if (p.estado === "nao_achei") return falar(`Não achei ${jogo} na sua biblioteca. ${PERGUNTA}`, PERGUNTA);
      if (p.estado === "ocupado") return falar(`O ${p.titulo} ainda está aberto. Feche esse jogo antes de abrir outro.`);
      return problema(p.estado);
    }
    case "CodigoIntent": {
      const codigo = String(r.intent.slots?.codigo?.value ?? "").replace(/\D/g, "");
      if (codigo.length !== 6) return falar("O código tem seis números. Diga de novo, um número de cada vez.", "Diga: código, e os seis números.");
      const estado = await banco("voz_parear", { alexa, codigo });
      if (estado === "ok") return falar("Pronto, o Noah Play está ligado à Alexa. " + PERGUNTA, PERGUNTA);
      if (estado === "espere") return falar("Foram muitas tentativas. Espere uma hora e tente com um código novo.");
      return falar("Esse código não vale. Confira o número no Noah e diga de novo.", "Diga: código, e os seis números.");
    }
    case "MelhorarImagemIntent":
      return falar("Ainda não consigo mudar a imagem por voz. No Moonlight da TV, use a maior resolução que o seu Fire Stick aceita, com sessenta quadros.");
    case "AMAZON.HelpIntent":
      return falar(AJUDA, PERGUNTA);
    case "AMAZON.StopIntent":
    case "AMAZON.CancelIntent":
    case "AMAZON.NavigateHomeIntent":
      return falar("Até mais.");
    default:
      return falar("Não entendi. " + AJUDA, PERGUNTA);
  }
}
