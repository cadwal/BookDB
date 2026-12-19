# Guia de importação

O BookDB pode importar sua coleção de livros existente a partir de um backup do Readerware — o próprio arquivo zip do backup ou a pasta de backup extraída. Seus livros chegam com suas capas, colaboradores, categorias, empréstimos e mutuários, e com seus volumes e capítulos.

## Fluxo do assistente de importação

1. **Selecionar Arquivo de Backup** — Escolha um zip de backup ou uma pasta extraída, e a coleção para a qual importar
2. **Prévia da Importação** — Veja o que o backup contém antes que algo seja gravado
3. **Livros já na sua biblioteca** — Escolha o que acontece com os livros que você já tem (exibido apenas quando há algum)
4. **Confirmar Importação** — Revise o resumo e responda às perguntas sobre moedas
5. **Importando** — Acompanhe o progresso enquanto os registros são importados
6. **Importação Concluída** — Revise o resultado

## Instruções passo a passo

## Etapa 1 — Selecionar um arquivo

Abra o assistente de importação em **Arquivo > Importar backup do Readerware…**.

Clique em **Procurar Arquivo Zip de Backup…** ou **Selecionar Pasta de Backup…** e selecione uma das opções a seguir:
- Um **zip de backup** do Readerware (.zip) — um arquivo de backup criado com a função *Backup* do Readerware
- Uma **pasta de backup** do Readerware — o conteúdo extraído desse zip

Escolha a **coleção** para onde vão os livros novos, ou digite um nome e clique em **Criar** para criar uma nova.

Clique em **Avançar** para ver a prévia.

## Etapa 2 — Prévia

Antes de gravar qualquer coisa, o BookDB lê o backup e mostra:
- **Total de registros** — quantos livros foram encontrados
- **Com ISBN** e **Sem ISBN**
- **Já na sua biblioteca** — livros que você já tem (veja a etapa 3)
- **Com capas**
- **Empréstimos** e **Mutuários** — quantos serão trazidos
- **Linhas de exemplo** — livros do backup, com título, autor, ISBN e capa

Tudo no backup que não puder chegar como foi escrito é sinalizado na prévia: clique na linha para ver os detalhes. Veja *O que a importação informa* mais abaixo.

Nenhum dado é importado até você clicar em **Importar** na etapa de confirmação.

## Etapa 3 — Livros já na sua biblioteca

Um livro do backup já está na sua biblioteca quando tem o mesmo ISBN de um dos seus. Um livro sem ISBN, ou cujo ISBN você corrigiu ou adicionou depois de importá-lo, é reconhecido pelo título e pelo dia em que foi cadastrado. Por isso, importar o mesmo backup duas vezes não adiciona nada duas vezes.

Esta etapa aparece apenas quando alguns livros já estão lá. Escolha o que acontece com eles:

- **Preencher o que falta** (o padrão) — cada campo vazio é preenchido a partir do backup, assim como cada lista da qual o livro não tem nenhum item: colaboradores, categorias, imagens de um tipo que lhe falta, volumes e capítulos, e empréstimos. Nada que você preencheu ou alterou é substituído. A etapa lista, livro por livro, cada campo que será preenchido e seu valor, antes que algo seja gravado.
- **Adicionar apenas livros novos** — esses livros ficam como estão. Os empréstimos deles ainda são trazidos.
- **Substituir pelos valores do backup** — cada valor que o backup contém substitui o da biblioteca.

Sua escolha é lembrada para a próxima importação. Você também pode defini-la em **Configurações > Importar**, em *Livros já na sua biblioteca*.

É assim que uma biblioteca importada com uma versão anterior do BookDB recebe o que esta versão traz: importe o mesmo backup de novo e preencha o que falta.

## Etapa 4 — Confirmar

A etapa de confirmação mostra o resumo e os livros que serão adicionados. Clique em **Importar** para começar.

## Moedas

O Readerware guarda um símbolo de moeda com cada livro, como `$` ou `kr`, e não a própria moeda, e um símbolo representa muitas moedas. Antes de a importação começar, o BookDB lista cada símbolo que seus livros com preço têm, com quantos livros o têm, e pergunta qual moeda ele significa. Um símbolo que é um código de moeda, ou que é o símbolo da moeda padrão da sua biblioteca, é respondido para você. **Importar** fica indisponível até que cada símbolo tenha uma resposta.

Um preço que o Readerware escreveu como 0.00 chega como sem preço: o Readerware escreve 0.00 em preços que ninguém informou. O mesmo vale para um valor do exemplar, um preço da Amazon ou uma classificação de vendas igual a zero. Um preço de venda zero ao lado de uma data de venda, ou um valor do exemplar zero ao lado de uma data de avaliação, é mantido, pois alguém o informou.

Uma biblioteca importada antes do BookDB 4.2 pode mostrar USD ao lado de cada preço, e 0.00 onde nenhum preço foi informado. **Ferramentas › Manutenção › Moedas** corrige os dois: lista cada moeda que seus preços têm, troca uma moeda por outra em toda a biblioteca (os valores não são convertidos) e limpa os preços zero. Cada alteração faz primeiro um backup de segurança.

## Etapa 5 — Progresso da importação

O BookDB importa os registros em lotes. A barra de progresso mostra quantos registros foram processados.

Você pode clicar em **Cancelar Importação** a qualquer momento. Os livros já importados são mantidos.

## Etapa 6 — Relatório da importação

O relatório final mostra:
- **Importados** — livros novos adicionados
- **Atualizados** e **Preenchido a partir do backup** — livros que você já tinha, e o que receberam
- **Ignorados**
- **Sinalizados (sem ISBN)**
- **Mutuários adicionados** e **Empréstimos adicionados**, e os que já estavam na biblioteca
- **Erros** e **Observações** — veja *O que a importação informa*

Sua lista de livros é atualizada quando o assistente fecha.

## Empréstimos e mutuários

Cada empréstimo chega vinculado ao seu livro e ao seu mutuário, com a data do empréstimo, a data de vencimento e a data de devolução. Um empréstimo com data de devolução chega como devolvido; um sem ela continua emprestado.

Cada mutuário chega com o que o Readerware deixa você preencher: nome e sobrenome, ID, status, e-mail, os dois telefones, fax, organização, as duas linhas de endereço, cidade, estado e CEP. Um mutuário que já está na biblioteca não é adicionado duas vezes.

## Volumes e capítulos

Os volumes e capítulos de um livro chegam com tudo o que o Readerware guarda sobre eles: o título de cada volume, e o título, autor, ilustrador, tradutor, editor, avaliação, favorito, número de leituras, comentários e link de cada capítulo. Você os vê na aba **Conteúdo** da janela **Detalhes Completos** do livro.

O Readerware dá a cada livro um volume padrão com capítulos vazios. Esses ficam para trás: um capítulo só chega se tiver um título, uma pessoa, uma avaliação, favorito, um número de leituras, comentários ou um link, e um volume só se tiver um título ou um capítulo assim.

Um livro que já está na sua biblioteca e tem volumes mantém os seus, e o relatório informa isso.

## Campos

Além dos campos habituais do livro, a importação traz o código de barras, o número próprio, o estado da capa, o preço e a data de venda, *comprador aguardando*, o peso com sua unidade (por exemplo, 7,8 onças) e o nível Lexile como o Readerware o escreveu ("710L", "AD590L"). A data **Atualizado** de um livro é a data em que o Readerware o atualizou pela última vez, não a hora da importação.

## O que a importação informa

A importação nunca descarta nada em silêncio. Na prévia e no relatório, ela menciona:
- Um valor que não consegue ler, como uma data, um preço ou um número sem sentido, com o livro e o campo.
- Um valor em uma coluna do Readerware para a qual o BookDB não tem lugar, e uma coluna que ela não conhece.
- Um item de lista, como uma editora ou uma localização, ao qual um livro se refere mas que o backup não contém.
- Um empréstimo cujo livro ou mutuário não chegou.

A contabilidade interna do Readerware (o layout dos registros, as datas da última execução, os papéis padrão de uma pessoa e a marca de formato do backup) fica de fora de propósito e não é mencionada.

## Formatos de arquivo compatíveis

| Formato | Criado por | Observações |
|---------|-----------|-------------|
| Zip | Readerware > Backup | Arquivo de backup com os dados dos livros e as imagens de capa |
| Pasta | Extrair o zip | O conteúdo extraído de um zip de backup do Readerware |
| Banco de dados ativo | Readerware (a pasta `.rw4`) | Convertido na hora — veja *Importar de um banco de dados ativo do Readerware* mais abaixo |

## Imagens de capa

As imagens de capa incluídas no arquivo de backup são importadas automaticamente e associadas a cada livro. Capas em **JPEG, PNG, GIF e BMP** são compatíveis.

## Várias imagens do mesmo tipo

Um livro pode acabar com mais de uma imagem do mesmo tipo — o Readerware costuma armazenar várias imagens de capa ou miniatura por livro, e elas podem ser importadas todas como o mesmo tipo (por exemplo, duas imagens de *Capa frontal*). O BookDB mantém todas as imagens, mas cada tipo mostra apenas uma na pré-visualização: a de menor ordem.

Esses livros são sinalizados na lista com um selo **!** na miniatura ("Tipos de imagem duplicados — verifique a aba Imagens").

Para resolver, abra o livro para edição e vá até a aba **Imagens**. Sempre que um tipo tiver duas ou mais imagens, aparece a seção **Gerenciar todas as imagens**, listando cada imagem. Para cada uma você pode:

- **Reatribuí-la a um tipo de imagem diferente** — por exemplo, mudar uma segunda *Capa frontal* para *Contracapa* ou *Lombada*.
- **Movê-la para cima ou para baixo dentro do tipo** — a imagem do topo (de menor ordem) se torna a pré-visualização daquele tipo.
- **Remover a imagem**.

Salve o livro para manter as alterações. Quando cada tipo tiver no máximo uma imagem, o selo **!** desaparece.

## Importar de um banco de dados ativo do Readerware

Se você não tem um backup, mas ainda tem seu banco de dados ativo do Readerware (a pasta `.rw4`, por ex. `MyBooks.rw4`), o BookDB pode lê-lo diretamente:

1. Abra **Arquivo > Importar banco de dados do Readerware…**.
2. Clique em **Procurar** e selecione sua pasta de banco de dados `.rw4`.
3. Clique em **Converter**. O BookDB copia o banco de dados primeiro — seu original nunca é aberto nem modificado — e o converte em uma pasta de backup.
4. Quando a conversão terminar, clique em **Abrir o assistente de importação** para continuar pelas mesmas etapas descritas acima. Empréstimos e mutuários chegam como a partir de um backup.

Isso requer uma configuração única: defina a pasta de ferramentas HSQLDB + Java em **Configurações > Importar**. Essa pasta deve conter `jre\bin\java.exe` e `lib\hsqldb.jar`.

### Versão do Readerware compatível

Este recurso oferece suporte a bancos de dados do **Readerware 4** — o formato `DBCATALOG40`, armazenado como um banco de dados HSQLDB 1.8.x. Imagens de capa e miniatura nos formatos **JPEG, PNG, GIF ou BMP** são importadas.

## Solução de problemas

**"Este não é um backup do Readerware"** — O arquivo ou a pasta não tem o arquivo de livros do Readerware. Escolha o arquivo zip do backup, ou a pasta em que ele foi extraído, criado com a função de backup do Readerware e não com uma exportação.

**Caracteres ilegíveis na prévia** — O BookDB cuida sozinho da codificação de caracteres do Readerware. Se os títulos ainda parecerem errados, o backup pode estar danificado — tente criar um backup novo no Readerware.

**Muitos livros já na sua biblioteca** — Se você já importou este backup, ou adicionou alguns de seus livros por pesquisa de ISBN, eles são encontrados e não são adicionados de novo. Escolha **Preencher o que falta** para manter tudo o que você editou, ou **Adicionar apenas livros novos** para deixar esses livros intactos.
