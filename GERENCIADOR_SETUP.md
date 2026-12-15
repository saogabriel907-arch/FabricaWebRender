# Configuração de teste do Gerenciador Web

## Arquitetura e segurança

O SQL Server é a fonte principal dos dados. As gravações do site entram em filas no Supabase; o SyncCloud valida e aplica cada operação em uma transação do SQL Server e, depois, sincroniza os dados de volta ao Supabase. Repetir uma solicitação não duplica a alteração: o identificador e o hash do pedido são registrados junto com a operação SQL.

As gravações permanecem desativadas por padrão. Nenhuma migração deste fluxo deve ser aplicada à produção e nenhuma publicação deve ser feita sem autorização operacional explícita. O site só aceita gravações quando `Gerenciador__WritesEnabled=true` e o e-mail autenticado corresponde exatamente a `Gerenciador__WritesAllowedEmail`. Use somente a conta individual autorizada para o operador responsável.

O SyncCloud deve ser compilado para .NET 10 estável e executado em um host com o runtime .NET 10 instalado. Não use builds de preview para operação real.

## Preparação em ambientes descartáveis

1. Crie um projeto Supabase de teste e um SQL Server descartável, isolados de produção. Use dados fictícios ou cópias controladas.
2. No Supabase de teste com as tabelas base já preparadas, aplique `database/supabase-gerenciador-operacoes.sql`, `database/supabase-gerenciador-baixas-fila.sql` e, por último, `database/supabase-gerenciador-operacoes-fila.sql`. Confirme a criação da fila geral, da fila de baixas e da tabela de reagentes.
3. No SQL Server descartável, aplique `FabricaWeb.SyncCloud/database/sqlserver-gerenciador-baixas.sql` e `FabricaWeb.SyncCloud/database/sqlserver-gerenciador-operacoes.sql`. O segundo script cria o ledger idempotente e adiciona o campo de setor usado pelos operadores.
4. Configure o site de teste com `Supabase__Url`, `Supabase__PublishableKey` e `Supabase__ServiceRoleKey`. A chave administrativa é exclusiva do servidor; nunca a coloque no navegador, no repositório, em `appsettings.json` ou em mensagens.
5. Configure o SyncCloud de teste com a connection string do SQL Server descartável e `SUPABASE_SECRET_KEY` para o projeto Supabase de teste. Deixe `FABRICAWEB_SYNC_PROCESS_WEB_OPERACOES` ausente ou diferente de `true` enquanto valida as migrações e a interface.
6. Crie a conta individual de teste no Supabase Auth, sem cadastro público, e atribua `gerenciador: true` em `app_metadata`. Configure `Gerenciador__WritesAllowedEmail` com o e-mail exato dessa conta; mantenha `Gerenciador__WritesEnabled=false`.
7. Execute o SyncCloud com `--once` e confirme primeiro que estoque, histórico, movimentos, OPs, operadores e reagentes sincronizam sem erro.
8. Teste as filas com gravações habilitadas somente no ambiente descartável. Valide entradas genéricas, recebimento de matéria-prima, edição de insumos e operadores, baixas e estornos, criação/edição de OP e produtos, histórico de matéria-prima e reagentes.
9. Para cada tipo de operação, valide dados inválidos, saldo insuficiente, OP fechada quando aplicável, repetição do mesmo identificador e reinício após o commit SQL antes da confirmação no Supabase. Confirme que não há duplicações e que a tela mostra pendências, conclusões ou rejeições corretamente.
10. Somente durante esse teste, habilite `Gerenciador__WritesEnabled=true` para a conta de teste e defina `FABRICAWEB_SYNC_PROCESS_WEB_OPERACOES=true` no processo SyncCloud de teste. Desabilite ambas as opções ao terminar.

## Recuperação de senha do Gerenciador

O login oferece recuperação de senha por e-mail. Configure `Gerenciador:PublicUrl` com a origem HTTPS pública do site e permita `https://<site>/Gerenciador/Login` em Supabase Auth URL Configuration. A pessoa define a senha no próprio site a partir do link de recuperação; nunca solicite ou armazene a senha fora do fluxo.

## Uso operacional futuro

Para alternar entre desktop e navegador, o SQL Server e o SyncCloud precisam estar ligados e conectados. Se o computador que processa a fila estiver indisponível, as solicitações do site permanecem pendentes; não considere uma solicitação concluída até a confirmação no painel.

Não habilite nem publique o fluxo em produção até que os testes descartáveis tenham sido aprovados e exista uma janela de mudança autorizada. A conta autorizada deve ser individual e não deve ser compartilhada entre operadores.
