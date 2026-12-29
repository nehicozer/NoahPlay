-- ============================================================
--  NOAH PLAY - servidor (Supabase): caixa de feedback
--  O app so consegue COLOCAR feedback aqui. Ler, mudar e apagar
--  fica so para o dono do projeto, pelo painel do Supabase.
--  As opcoes de cada tipo ficam em src/Nucleo/Feedback.cs.
-- ============================================================

create table public.feedback (
  id          uuid primary key,                      -- criado no app: reenviar nao duplica
  criado_em   timestamptz not null default now(),
  tipo        text not null check (tipo in ('gostei', 'ideia', 'problema')),
  nota        smallint check (nota between 1 and 5),
  marcas      text[] not null default '{}'
              check (cardinality(marcas) <= 8 and array_to_string(marcas, ',', '?') ~ '^[a-z_,]{0,200}$'),
  texto       text not null default '' check (char_length(texto) <= 1000),
  versao      text not null default '' check (char_length(versao) <= 40),
  windows     text not null default '' check (char_length(windows) <= 40),
  tela        text not null default '' check (char_length(tela) <= 20),
  controle    boolean not null default false,        -- respondeu com controle ligado
  instalacao  uuid not null,                         -- numero sorteado no PC; nao identifica a pessoa
  -- organizacao (o app nao alcanca estas colunas)
  situacao    text not null default 'novo' check (situacao in ('novo', 'lido', 'planejado', 'feito', 'descartado')),
  anotacao    text not null default ''
);
create index feedback_criado_em on public.feedback (criado_em desc);
create index feedback_instalacao on public.feedback (instalacao, criado_em desc);

-- ---------- quem pode o que ----------
alter table public.feedback enable row level security;
revoke all on public.feedback from anon, authenticated;
grant insert (id, tipo, nota, marcas, texto, versao, windows, tela, controle, instalacao)
  on public.feedback to anon;
create policy "o app so envia" on public.feedback for insert to anon with check (true);

-- ---------- freio contra excesso ----------
create schema interno;   -- fora da API: nada daqui aparece na internet
revoke all on schema interno from public;

create function interno.freio_feedback() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if (select count(*) from public.feedback
      where instalacao = new.instalacao and criado_em > now() - interval '1 hour') >= 10
  or (select count(*) from public.feedback
      where criado_em > now() - interval '1 hour') >= 300 then
    raise sqlstate 'PT429' using message = 'Muitos envios em pouco tempo. Tente mais tarde.';
  end if;
  return new;
end $$;
revoke all on function interno.freio_feedback() from public;
create trigger freio before insert on public.feedback
  for each row execute function interno.freio_feedback();

-- ---------- leitura organizada ----------
create view interno.resumo as
  select date_trunc('week', criado_em)::date as semana, tipo, marca,
         count(*) as vezes, count(distinct instalacao) as pessoas, round(avg(nota), 1) as nota_media
  from public.feedback left join lateral unnest(marcas) as marca on true
  where situacao <> 'descartado'
  group by 1, 2, 3;

create view interno.para_ler as
  select criado_em, tipo, nota, marcas, texto, versao, windows, tela, controle, id
  from public.feedback where situacao = 'novo' order by criado_em;
