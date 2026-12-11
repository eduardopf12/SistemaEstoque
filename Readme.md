# Sistema de Estoque

Aplicação web para controlar produtos, equipamentos patrimoniados e movimentações de estoque em uma equipe de TI. A ficha do patrimônio reúne localização registrada, histórico e chamados de garantia.

## Funcionalidades

| Área | Recursos |
|---|---|
| **Produtos** | Catálogo com fotos, saldo e estoque mínimo, ajuste de saldo com auditoria e distribuição dos patrimônios por setor ou unidade. |
| **Movimentações** | Entradas e saídas individuais ou em lotes de até 50 itens, inclusão de patrimônios por lista, prévia dos saldos, comprovante de lote e exportação para Excel e PDF. |
| **Devoluções** | Recebimento parcial ou completo vinculado à saída original. A central permite consultar pendências e concluídas e abrir os respectivos lançamentos. |
| **Correção de cadastros** | Checklist dos patrimônios do produto de origem, indicação de impedimentos, prévia do impacto nos saldos e auditoria. Sequências compatíveis podem ser corrigidas juntas. |
| **Patrimônio** | Ficha individual, localização atual, histórico por unidade com PDF e identificação de possíveis duplicatas em formatos como `61-66291` e `61000000066291`. |
| **Termos de entrada e saída** | Busca por prefixo, colagem de patrimônios, seleção de movimentações e emissão em Word. Um termo reúne até 50 movimentações, distribuídas em folhas de até sete linhas. O comprovante do lote dá acesso ao Word emitido. |
| **Operações** | Transferências com confirmação de recebimento, conferência de inventário, chamados de garantia e central de pendências com atalhos para as listas. |
| **Administração** | Usuários e permissões por perfil, revisão de acessos, auditoria por patrimônio, backups e diagnóstico da conexão, das migrações e do conversor de PDF. |

## Fluxos frequentes

- **Registrar uma saída e emitir o termo:** em **Movimentações → Registrar em lote**, selecione **Saída**, informe o setor e inclua os patrimônios. Use **Ver prévia e conferir** e então **Registrar lote e emitir termo**.
- **Registrar uma devolução parcial:** abra a saída ou o comprovante do lote, escolha a opção de devolução e marque os equipamentos recebidos.
- **Consultar uma unidade:** em **Operações → Histórico por unidade**, informe o setor e o período. Use **Baixar PDF** para salvar o relatório.
- **Verificar a instalação:** em **Administração → Diagnóstico da instalação**, confira o banco configurado, as migrações pendentes e a presença do conversor de PDF.

## Tecnologias e requisitos

- .NET SDK 9, ASP.NET Core MVC, Razor e Bootstrap.
- Entity Framework Core 9 com Pomelo e MySQL ou MariaDB.
- ClosedXML para Excel e Rotativa com wkhtmltopdf para download direto de PDF.

## Executar localmente

Na raiz do projeto, configure a conexão do seu ambiente com **User Secrets**. Substitua os campos de exemplo pelos dados do seu banco.

~~~bash
git clone https://github.com/eduardopf12/SistemaEstoque.git
cd SistemaEstoque
dotnet restore Estoque-Prod.csproj
dotnet tool restore
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=127.0.0.1;Port=3306;Database=estoque_prod;User ID=USUARIO;Password=SENHA;" --project Estoque-Prod.csproj
dotnet ef database update --project Estoque-Prod.csproj --startup-project Estoque-Prod.csproj --context AppDbContext
dotnet run --project Estoque-Prod.csproj
~~~

Na VM, forneça a conexão na configuração do serviço, por exemplo pela variável `ConnectionStrings__DefaultConnection`. Se precisar fixar a versão do banco, use `Database__ServerVersion` com um valor compatível com o servidor, como `10.11.14-mariadb`.

## Atualizar uma instalação existente

1. Faça um backup do banco em uso na VM.
2. Confira as migrações registradas em `__EFMigrationsHistory`. Aplique ao banco existente as migrações pendentes antes de instalar a nova versão.
3. Gere a publicação Release com `dotnet publish Estoque-Prod.csproj -c Release -o ./bin/publicacao`.
4. Atualize os arquivos da aplicação, preserve a configuração do serviço, as imagens enviadas e os backups, e reinicie o serviço. Confira o resultado em **Administração → Diagnóstico da instalação**.

Para gerar um SQL de atualização, execute o comando abaixo substituindo `MIGRACAO_APLICADA` e `MIGRACAO_ALVO` pelos identificadores que correspondem à instalação.

~~~bash
dotnet ef migrations script MIGRACAO_APLICADA MIGRACAO_ALVO --project Estoque-Prod.csproj --startup-project Estoque-Prod.csproj --context AppDbContext --output atualizar.sql
~~~

Para o download direto de PDF, disponibilize o binário do sistema operacional em `wwwroot/Rotativa`. No Linux, verifique a permissão de execução de `wkhtmltopdf`. Os relatórios de movimentações e por unidade oferecem impressão pelo navegador quando o conversor falha.

## Estrutura do repositório

- `Controllers`, `Models`, `Services` e `Views` contêm a aplicação MVC.
- `Data` e `Migrations` definem o acesso ao banco e sua evolução.
- `ModelosDocumentos` contém o modelo Word das autorizações.
- `wwwroot` contém os recursos da interface. Credenciais, imagens enviadas e backups ficam fora do Git.

Desenvolvido por Eduardo Ferreira.
