# Guia de importação

O BookDB pode importar a sua coleção de livros existente a partir de uma cópia de segurança do Readerware — o próprio ficheiro zip ou a pasta extraída. Os seus livros chegam com as capas, colaboradores, categorias, empréstimos e requisitantes, e com os seus volumes e capítulos.

## Fluxo do assistente de importação

1. **Selecionar Ficheiro de Cópia de Segurança** — Escolha um ficheiro zip ou uma pasta extraída, e a coleção para onde importar
2. **Pré-visualizar Importação** — Veja o que a cópia de segurança contém antes de algo ser escrito
3. **Livros já na sua biblioteca** — Escolha o que acontece aos livros que já tem (mostrado apenas quando existem)
4. **Confirmar Importação** — Reveja o resumo e responda às perguntas sobre moedas
5. **A importar** — Acompanhe o progresso enquanto os registos são importados
6. **Importação Concluída** — Reveja o resultado

## Instruções passo a passo

## Passo 1 — Selecionar um ficheiro

Abra o assistente de importação em **Ficheiro > Importar cópia de segurança do Readerware…**.

Clique em **Procurar Ficheiro Zip de Cópia de Segurança…** ou **Selecionar Pasta de Cópia de Segurança…** e selecione um dos seguintes:
- Um **ficheiro zip de cópia de segurança** do Readerware (.zip) — um arquivo criado com a função *Backup* do Readerware
- Uma **pasta de cópia de segurança** do Readerware — o conteúdo extraído desse zip

Escolha a **coleção** para onde vão os livros novos, ou escreva um nome e clique em **Criar** para criar uma nova.

Clique em **Seguinte** para ver a pré-visualização.

## Passo 2 — Pré-visualização

Antes de escrever o que quer que seja, o BookDB lê a cópia de segurança e mostra:
- **Total de registos** — quantos livros foram encontrados
- **Com ISBN** e **Sem ISBN**
- **Já na sua biblioteca** — livros que já tem (ver o passo 3)
- **Com capas**
- **Empréstimos** e **Requisitantes** — quantos serão trazidos
- **Linhas de exemplo** — livros da cópia de segurança, com título, autor, ISBN e capa

Tudo o que na cópia de segurança não possa chegar tal como foi escrito é assinalado na pré-visualização: clique na linha para ver os pormenores. Ver *O que a importação indica* mais abaixo.

Nenhum dado é importado até clicar em **Importar** no passo de confirmação.

## Passo 3 — Livros já na sua biblioteca

Um livro da cópia de segurança já está na sua biblioteca quando tem o mesmo ISBN que um dos seus. Um livro sem ISBN, ou cujo ISBN corrigiu ou acrescentou depois de o importar, é reconhecido pelo título e pelo dia em que foi registado. Por isso, importar a mesma cópia de segurança duas vezes não acrescenta nada duas vezes.

Este passo aparece apenas quando alguns livros já lá estão. Escolha o que lhes acontece:

- **Preencher o que falta** (a predefinição) — cada campo vazio é preenchido a partir da cópia de segurança, tal como cada lista da qual o livro não tem nenhum elemento: colaboradores, categorias, imagens de um tipo que lhe falta, volumes e capítulos, e empréstimos. Nada do que preencheu ou alterou é substituído. O passo lista, livro a livro, cada campo que será preenchido e o seu valor, antes de algo ser escrito.
- **Adicionar apenas livros novos** — esses livros ficam como estão. Os seus empréstimos continuam a ser trazidos.
- **Substituir pelos valores da cópia de segurança** — cada valor que a cópia de segurança contém substitui o da biblioteca.

A sua escolha é lembrada para a próxima importação. Também a pode definir em **Definições > Importação**, em *Livros já na sua biblioteca*.

É assim que uma biblioteca importada com uma versão anterior do BookDB recebe o que esta versão traz: importe de novo a mesma cópia de segurança e preencha o que falta.

## Passo 4 — Confirmar

O passo de confirmação mostra o resumo e os livros que serão adicionados. Clique em **Importar** para começar.

## Moedas

O Readerware guarda um símbolo de moeda com cada livro, como `$` ou `kr`, e não a moeda propriamente dita, e um símbolo representa muitas moedas. Antes de a importação começar, o BookDB lista cada símbolo que os seus livros com preço indicam, com quantos livros o indicam, e pergunta que moeda significa. Um símbolo que é um código de moeda, ou que é o próprio símbolo da moeda predefinida da sua biblioteca, é respondido automaticamente. **Importar** fica indisponível até que cada símbolo tenha resposta.

Um preço que o Readerware escreveu como 0.00 é importado como sem preço: o Readerware escreve 0.00 em preços que ninguém preencheu. O mesmo vale para um valor do exemplar, um preço da Amazon ou uma posição de vendas a zero. Um preço de venda a zero ao lado de uma data de venda, ou um valor do exemplar a zero ao lado de uma data de avaliação, é mantido, porque alguém o preencheu.

Uma biblioteca importada antes do BookDB 4.2 pode mostrar USD ao lado de cada preço, e 0.00 onde não foi preenchido nenhum preço. **Ferramentas › Manutenção › Moedas** corrige ambas as coisas: lista cada moeda que os seus preços indicam, troca uma moeda por outra em toda a biblioteca (os montantes não são convertidos) e limpa os preços a zero. Cada alteração faz primeiro uma cópia de segurança.

## Passo 5 — Progresso da importação

O BookDB importa os registos em lotes. A barra de progresso mostra quantos registos foram processados.

Pode clicar em **Cancelar Importação** a qualquer momento. Os livros já importados são mantidos.

## Passo 6 — Relatório de importação

O relatório final mostra:
- **Importados** — livros novos adicionados
- **Atualizados** e **Preenchido a partir da cópia de segurança** — livros que já tinha, e o que receberam
- **Ignorados**
- **Marcados (sem ISBN)**
- **Requisitantes adicionados** e **Empréstimos adicionados**, e os que já estavam na biblioteca
- **Erros** e **Observações** — ver *O que a importação indica*

A sua lista de livros é atualizada quando o assistente fecha.

## Empréstimos e requisitantes

Cada empréstimo chega ligado ao seu livro e ao seu requisitante, com a data do empréstimo, a data de devolução prevista e a data em que foi devolvido. Um empréstimo com data de devolução chega como devolvido; um sem ela continua emprestado.

Cada requisitante chega com o que o Readerware lhe permite preencher: nome próprio e apelido, ID, estado, e-mail, os dois telefones, fax, organização, as duas linhas de morada, localidade, distrito e código postal. Um requisitante que já está na biblioteca não é adicionado duas vezes.

## Volumes e capítulos

Os volumes e capítulos de um livro chegam com tudo o que o Readerware guarda sobre eles: o título de cada volume, e o título, autor, ilustrador, tradutor, editor, classificação, favorito, número de leituras, comentários e ligação de cada capítulo. Pode vê-los no separador **Conteúdo** da janela **Detalhes Completos** do livro.

O Readerware dá a cada livro um volume predefinido com capítulos vazios. Esses ficam para trás: um capítulo só chega se tiver um título, uma pessoa, uma classificação, favorito, um número de leituras, comentários ou uma ligação, e um volume só se tiver um título ou um capítulo assim.

Um livro que já está na sua biblioteca e tem volumes mantém os seus, e o relatório indica-o.

## Campos

Além dos campos habituais do livro, a importação traz o código de barras, o número próprio, a condição da capa, o preço e a data de venda, *comprador à espera*, o peso com a sua unidade (por exemplo, 7,8 onças) e o nível Lexile tal como o Readerware o escreveu ("710L", "AD590L"). A data **Atualizado** de um livro é a data em que o Readerware o atualizou pela última vez, não a hora da importação.

## O que a importação indica

A importação nunca descarta nada em silêncio. Na pré-visualização e no relatório, indica:
- Um valor que não consegue ler, como uma data, um preço ou um número sem sentido, com o livro e o campo.
- Um valor numa coluna do Readerware para a qual o BookDB não tem lugar, e uma coluna que não conhece.
- Um elemento de lista, como uma editora ou uma localização, a que um livro se refere mas que a cópia de segurança não contém.
- Um empréstimo cujo livro ou requisitante não chegou.

A contabilidade interna do Readerware (a disposição dos registos, as datas da última execução, os papéis predefinidos de uma pessoa e a marca de formato da cópia de segurança) fica de fora de propósito e não é indicada.

## Formatos de ficheiro suportados

| Formato | Criado por | Notas |
|---------|-----------|-------|
| Zip | Readerware > Backup | Arquivo de backup contendo dados de livros e imagens de capa |
| Pasta | Extrair o zip | O conteúdo extraído de um zip de backup do Readerware |
| Base de dados ativa | Readerware (a pasta `.rw4`) | Convertida no momento — ver *Importar de uma base de dados ativa do Readerware* mais abaixo |

## Imagens de capa

As imagens de capa incorporadas no arquivo de backup são importadas automaticamente e associadas a cada livro. São suportadas capas em **JPEG, PNG, GIF e BMP**.

## Várias imagens do mesmo tipo

Um livro pode acabar com mais do que uma imagem do mesmo tipo — o Readerware costuma armazenar várias imagens de capa ou miniatura por livro, e estas podem ser importadas todas como o mesmo tipo (por exemplo, duas imagens de *Capa frontal*). O BookDB mantém todas as imagens, mas cada tipo mostra apenas uma na pré-visualização: a de ordem mais baixa.

Estes livros são assinalados na lista com um emblema **!** na miniatura ("Tipos de imagem duplicados — consulte o separador Imagens").

Para resolver, abra o livro para edição e vá ao separador **Imagens**. Sempre que um tipo tiver duas ou mais imagens, aparece a secção **Gerir todas as imagens**, que lista cada imagem. Para cada uma pode:

- **Reatribuí-la a um tipo de imagem diferente** — por exemplo, alterar uma segunda *Capa frontal* para *Contracapa* ou *Lombada*.
- **Movê-la para cima ou para baixo dentro do tipo** — a imagem do topo (de ordem mais baixa) torna-se a pré-visualização desse tipo.
- **Remover a imagem**.

Guarde o livro para manter as alterações. Quando cada tipo tiver no máximo uma imagem, o emblema **!** desaparece.

## Importar de uma base de dados ativa do Readerware

Se não tem uma cópia de segurança, mas ainda tem a sua base de dados ativa do Readerware (a pasta `.rw4`, por ex. `MyBooks.rw4`), o BookDB pode lê-la diretamente:

1. Abra **Ficheiro > Importar base de dados do Readerware…**.
2. Clique em **Procurar** e selecione a sua pasta de base de dados `.rw4`.
3. Clique em **Converter**. O BookDB copia primeiro a base de dados — o seu original nunca é aberto nem modificado — e converte-a numa pasta de cópia de segurança.
4. Quando a conversão terminar, clique em **Abrir o assistente de importação** para continuar pelos mesmos passos descritos acima. Os empréstimos e requisitantes chegam tal como a partir de uma cópia de segurança.

Isto requer uma configuração única: defina a pasta de ferramentas HSQLDB + Java em **Definições > Importação**. Essa pasta deve conter `jre\bin\java.exe` e `lib\hsqldb.jar`.

### Versão do Readerware suportada

Esta funcionalidade suporta bases de dados do **Readerware 4** — o formato `DBCATALOG40`, armazenado como uma base de dados HSQLDB 1.8.x. As imagens de capa e miniatura nos formatos **JPEG, PNG, GIF ou BMP** são importadas.

## Resolução de problemas

**"Isto não é uma cópia de segurança do Readerware"** — O ficheiro ou a pasta não tem o ficheiro de livros do Readerware. Escolha o ficheiro zip da cópia de segurança, ou a pasta para onde foi extraído, criado com a função de backup do Readerware e não com uma exportação.

**Caracteres ilegíveis na pré-visualização** — O BookDB trata sozinho da codificação de caracteres do Readerware. Se os títulos continuarem a parecer errados, a cópia de segurança pode estar danificada — tente criar uma nova cópia de segurança no Readerware.

**Muitos livros já na sua biblioteca** — Se já importou esta cópia de segurança, ou adicionou alguns dos seus livros por pesquisa de ISBN, eles são encontrados e não voltam a ser adicionados. Escolha **Preencher o que falta** para manter tudo o que editou, ou **Adicionar apenas livros novos** para deixar esses livros intactos.
