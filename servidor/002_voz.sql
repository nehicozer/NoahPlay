-- ============================================================
--  NOAH PLAY - servidor (Supabase): pedidos de voz da Alexa
--  Alexa -> funcao "alexa" (servidor/alexa) -> esta fila -> ajudante
--  do Noah no PC (src/Nucleo/Voz.cs), que pergunta de tempos em tempos.
--  Nada entra no PC pela internet: e sempre o PC que pergunta.
--
--  O PC se identifica por uma chave sorteada nele; aqui fica so o resumo
--  (sha256) dela. A Alexa se liga ao PC por um codigo de 6 numeros que
--  aparece no Noah e vale 10 minutos.
-- ============================================================

create table interno.voz_pc (
  id         uuid primary key default gen_random_uuid(),
  chave      bytea not null unique,        -- sha256 da chave do PC
  alexa      text unique,                  -- sha256 da conta na skill; null = ainda nao ligado
  codigo     text unique,
  codigo_ate timestamptz,
  criado_em  timestamptz not null default now(),
  visto_em   timestamptz not null default now()
);
create table interno.voz_pedido (
  id        bigint generated always as identity primary key,
  pc        uuid not null references interno.voz_pc on delete cascade,
  acao      text not null check (acao in ('abrir', 'jogo')),
  jogo      text not null default '' check (char_length(jogo) <= 100),
  criado_em timestamptz not null default now(),
  entregue  boolean not null default false,
  resposta  text check (resposta in ('ok', 'nao_achei', 'ocupado')),
  titulo    text check (char_length(titulo) <= 100)
);
create index voz_pedido_pc on interno.voz_pedido (pc, id);
create table interno.voz_tentativa (
  alexa text not null,
  em    timestamptz not null default now()
);
create index voz_tentativa_alexa on interno.voz_tentativa (alexa, em);
alter table interno.voz_pc enable row level security;
alter table interno.voz_pedido enable row level security;
alter table interno.voz_tentativa enable row level security;

-- ---------- chamadas do PC (chave publica + chave do PC) ----------

-- Registra o PC, se for novo, e devolve um codigo para falar a Alexa.
create function public.voz_codigo(chave text) returns text
language plpgsql security definer set search_path = '' as $$
declare
  resumo bytea;
  novo text;
begin
  if chave is null or chave !~ '^[0-9a-f]{64}$' then raise sqlstate 'PT400' using message = 'chave invalida'; end if;
  resumo := sha256(convert_to(chave, 'UTF8'));
  delete from interno.voz_pc p where p.alexa is null and p.visto_em < now() - interval '1 day';
  update interno.voz_pc p set codigo = null, codigo_ate = null where p.codigo_ate < now();
  if not exists (select 1 from interno.voz_pc p where p.chave = resumo)
     and (select count(*) from interno.voz_pc p where p.criado_em > now() - interval '1 hour') >= 100 then
    raise sqlstate 'PT429' using message = 'Muitos pedidos em pouco tempo. Tente mais tarde.';
  end if;
  loop
    -- gen_random_uuid e sorteio forte; comeca em 100000 porque a Alexa come o zero da frente
    novo := (100000 + ('x' || left(replace(gen_random_uuid()::text, '-', ''), 8))::bit(32)::bigint % 900000)::text;
    exit when not exists (select 1 from interno.voz_pc p where p.codigo = novo);
  end loop;
  insert into interno.voz_pc as p (chave, codigo, codigo_ate) values (resumo, novo, now() + interval '10 minutes')
    on conflict on constraint voz_pc_chave_key do update set codigo = excluded.codigo, codigo_ate = excluded.codigo_ate, visto_em = now();
  return novo;
end $$;

-- O ajudante chama a cada 3 segundos. Entrega cada pedido uma vez so; pedido velho nao vale mais.
create function public.voz_buscar(chave text) returns json
language plpgsql security definer set search_path = '' as $$
declare
  meu interno.voz_pc;
  p interno.voz_pedido;
begin
  update interno.voz_pc x set visto_em = now() where x.chave = sha256(convert_to(voz_buscar.chave, 'UTF8')) returning * into meu;
  if not found then return json_build_object('registrado', false); end if;
  update interno.voz_pedido q set entregue = true where q.id = (
    select w.id from interno.voz_pedido w
    where w.pc = meu.id and not w.entregue and w.criado_em > now() - interval '20 seconds'
    order by w.id desc limit 1 for update skip locked) returning * into p;
  return json_build_object('registrado', true, 'ligado', meu.alexa is not null,
    'pedido', p.id, 'acao', p.acao, 'jogo', p.jogo);
end $$;

create function public.voz_responder(chave text, pedido bigint, resposta text, titulo text) returns void
language sql security definer set search_path = '' as $$
  update interno.voz_pedido q
     set resposta = voz_responder.resposta, titulo = left(voz_responder.titulo, 100)
    from interno.voz_pc x
   where q.id = voz_responder.pedido and q.pc = x.id and q.entregue and q.resposta is null
     and x.chave = sha256(convert_to(voz_responder.chave, 'UTF8'))
$$;

create function public.voz_desligar(chave text) returns void
language sql security definer set search_path = '' as $$
  delete from interno.voz_pc x where x.chave = sha256(convert_to(voz_desligar.chave, 'UTF8'))
$$;

-- ---------- chamadas da funcao "alexa" (so a chave secreta) ----------

-- 'ok', 'errado' ou 'espere' (5 tentativas por hora em cada conta)
create function public.voz_parear(alexa text, codigo text) returns text
language plpgsql security definer set search_path = '' as $$
declare
  alvo uuid;
begin
  perform pg_advisory_xact_lock(hashtext(voz_parear.alexa));
  delete from interno.voz_tentativa t where t.em < now() - interval '1 hour';
  if (select count(*) from interno.voz_tentativa t where t.alexa = voz_parear.alexa) >= 5 then return 'espere'; end if;
  select x.id into alvo from interno.voz_pc x where x.codigo = voz_parear.codigo and x.codigo_ate > now() for update;
  if not found then
    insert into interno.voz_tentativa (alexa) values (voz_parear.alexa);
    return 'errado';
  end if;
  update interno.voz_pc x set alexa = null where x.alexa = voz_parear.alexa and x.id <> alvo;
  update interno.voz_pc x set alexa = voz_parear.alexa, codigo = null, codigo_ate = null where x.id = alvo;
  return 'ok';
end $$;

-- Poe o pedido na fila. estado: 'ok', 'sem_pc' (nao pareado) ou 'desligado' (o PC nao pergunta ha 15 s)
create function public.voz_pedir(alexa text, acao text, jogo text) returns json
language plpgsql security definer set search_path = '' as $$
declare
  meu interno.voz_pc;
  novo bigint;
begin
  select * into meu from interno.voz_pc x where x.alexa = voz_pedir.alexa;
  if not found then return json_build_object('estado', 'sem_pc'); end if;
  if meu.visto_em < now() - interval '15 seconds' then return json_build_object('estado', 'desligado'); end if;
  delete from interno.voz_pedido q where q.pc = meu.id and q.criado_em < now() - interval '1 hour';
  update interno.voz_pedido q set entregue = true where q.pc = meu.id and not q.entregue; -- vale o ultimo
  insert into interno.voz_pedido (pc, acao, jogo) values (meu.id, voz_pedir.acao, left(voz_pedir.jogo, 100)) returning id into novo;
  return json_build_object('estado', 'ok', 'pedido', novo);
end $$;

create function public.voz_situacao(alexa text, pedido bigint) returns json
language sql stable security definer set search_path = '' as $$
  select json_build_object('resposta', q.resposta, 'titulo', q.titulo)
    from interno.voz_pedido q join interno.voz_pc x on x.id = q.pc
   where q.id = voz_situacao.pedido and x.alexa = voz_situacao.alexa
$$;

-- ---------- quem pode o que ----------
revoke all on function public.voz_codigo(text), public.voz_buscar(text), public.voz_responder(text, bigint, text, text),
  public.voz_desligar(text), public.voz_parear(text, text), public.voz_pedir(text, text, text),
  public.voz_situacao(text, bigint) from public, anon, authenticated;
grant execute on function public.voz_codigo(text), public.voz_buscar(text), public.voz_responder(text, bigint, text, text),
  public.voz_desligar(text) to anon;
grant execute on function public.voz_parear(text, text), public.voz_pedir(text, text, text),
  public.voz_situacao(text, bigint) to service_role;
