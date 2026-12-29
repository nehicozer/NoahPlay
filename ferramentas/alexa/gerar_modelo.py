# Gera modelo-pt-BR.json, as frases da skill, para colar em Build > Interaction Model > JSON Editor.
# Os nomes de jogos vem do catalogo e sao so exemplos: a Alexa aceita outros nomes tambem.
import json, os, re, unicodedata

aqui = os.path.dirname(os.path.abspath(__file__))
nomes = {}
with open(os.path.join(aqui, "..", "..", "catalogo", "index.tsv"), encoding="utf-8-sig") as f:
    for linha in f:
        p = linha.rstrip("\n").split("\t")
        if len(p) < 3: continue
        nome = re.sub(r"[®™©]", "", p[2])
        nome = re.sub(r"[^\w\s.'&-]", " ", nome, flags=re.UNICODE)
        nome = re.sub(r"\s+", " ", nome).strip()[:140]
        chave = unicodedata.normalize("NFKD", nome).encode("ascii", "ignore").decode().lower()
        if chave: nomes.setdefault(chave, nome)
for extra in ["FC 26", "FIFA", "Fortnite", "Roblox", "Minecraft", "Valorant", "League of Legends", "CS 2", "GTA 5",
              "Red Dead 2", "Plants vs. Zombies", "Rocket League", "Forza", "Call of Duty"]:
    nomes.setdefault(extra.lower(), extra)

modelo = {"interactionModel": {"languageModel": {
    "invocationName": "noah play",
    "intents": [
        {"name": "AbrirJogoIntent", "slots": [{"name": "jogo", "type": "NOAH_JOGO"}], "samples": [
            "{jogo}", "abrir {jogo}", "abrir o {jogo}", "abrir a {jogo}", "abre {jogo}", "abre o {jogo}", "abre a {jogo}",
            "abra {jogo}", "abra o {jogo}", "abra a {jogo}", "jogar {jogo}", "jogar o {jogo}", "quero jogar {jogo}",
            "quero jogar o {jogo}", "iniciar {jogo}", "iniciar o {jogo}", "inicia o {jogo}", "abrir o jogo {jogo}",
            "abre o jogo {jogo}", "bota o {jogo}", "coloca o {jogo}", "vamos jogar {jogo}"]},
        {"name": "CodigoIntent", "slots": [{"name": "codigo", "type": "AMAZON.NUMBER"}], "samples": [
            "código {codigo}", "o código é {codigo}", "meu código é {codigo}", "conectar {codigo}", "conectar código {codigo}",
            "conectar com o código {codigo}", "ligar com o código {codigo}", "usar o código {codigo}"]},
        {"name": "MelhorarImagemIntent", "slots": [], "samples": [
            "melhorar a imagem", "melhora a imagem", "melhorar a resolução", "melhora a resolução", "melhorar a qualidade",
            "deixar a imagem melhor", "a imagem está borrada", "a imagem está ruim", "aumentar a resolução"]},
        {"name": "AMAZON.HelpIntent", "samples": []}, {"name": "AMAZON.StopIntent", "samples": []},
        {"name": "AMAZON.CancelIntent", "samples": []}, {"name": "AMAZON.NavigateHomeIntent", "samples": []},
        {"name": "AMAZON.FallbackIntent", "samples": []}],
    "types": [{"name": "NOAH_JOGO", "values": [{"name": {"value": n}} for n in sorted(nomes.values(), key=str.lower)]}]}}}
destino = os.path.join(aqui, "modelo-pt-BR.json")
with open(destino, "w", encoding="utf-8", newline="\n") as f:
    json.dump(modelo, f, ensure_ascii=False, indent=1)
    f.write("\n")
print(len(nomes), "jogos")
