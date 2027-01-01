-- NOAH PLUS: chaves, teste de 7 dias e segredos do servidor.
-- Ninguem de fora le nem escreve: RLS ligado sem politicas; so as funcoes do servidor usam.
create table public.licencas (
  chave text primary key,
  email text not null default '',
  nome text not null default '',
  pc text,                        -- um computador por vez
  ultimo_pc text,                 -- lembra o computador mesmo depois de soltar
  trocou_em timestamptz,          -- ultima troca de computador
  estado text not null default 'ativa' check (estado in ('ativa','atrasada','cancelada','reembolsada')),
  vale_ate timestamptz,           -- null = sem prazo (chave do dono)
  assinatura text unique,         -- numero da assinatura (ou do pedido) na Kiwify
  email_enviado boolean not null default false,
  criada_em timestamptz not null default now()
);
create table public.testes (pc text primary key, inicio timestamptz not null default now());
create table public.segredos (nome text primary key, valor text not null);

alter table public.licencas enable row level security;
alter table public.testes enable row level security;
alter table public.segredos enable row level security;
revoke all on public.licencas, public.testes, public.segredos from anon, authenticated;
