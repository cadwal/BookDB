# Glossário de campos

Descrições de todos os campos no BookDB. Os campos marcados como *opcionais* não precisam ser preenchidos para salvar um livro.

## Informações do título

| Campo | Descrição |
|-------|-----------|
| Título | O título principal do livro. Obrigatório. |
| Subtítulo | Uma linha de título secundária, normalmente exibida abaixo do título principal na capa. *Opcional.* |
| Título alternativo | Um título alternativo ou no idioma original (ex.: o título em inglês de uma obra traduzida). *Opcional.* |

## Colaboradores

| Campo | Descrição |
|-------|-----------|
| Autores / Colaboradores | As pessoas envolvidas na criação do livro — Autor, Editor, Ilustrador, Designer e outras funções. Cada colaborador é um registro de pessoa vinculado ao livro com uma função. |

## Detalhes de publicação

| Campo | Descrição |
|-------|-----------|
| Editora | A editora que publicou o livro. *Opcional.* |
| Local de publicação | A cidade ou país de publicação. *Opcional.* |
| Ano de publicação | O ano de publicação. Armazenado como texto para suportar datas parciais ou aproximadas como "ca. 1950". *Opcional.* |
| Data de copyright | O ano de copyright, que pode diferir da data de publicação em edições posteriores. *Opcional.* |
| Formato | O formato físico: Capa dura, Brochura, Letra grande, etc. *Opcional.* |
| Edição | A edição do livro: Primeira, Segunda, Revisada, etc. *Opcional.* |
| Páginas | O número total de páginas. *Opcional.* |
| Idioma | O idioma do texto do livro. *Opcional.* |

## Identificadores

| Campo | Descrição |
|-------|-----------|
| ISBN | O Número Internacional Normalizado do Livro (ISBN-10 ou ISBN-13). Usado para pesquisa de metadados e detecção de duplicatas. *Opcional.* |
| ISSN | O Número Internacional Normalizado para Publicações Seriadas, para periódicos. *Opcional.* |
| LCCN | Número de controle da Biblioteca do Congresso. *Opcional.* |
| Classificação decimal de Dewey | Código de classificação decimal de Dewey. *Opcional.* |
| Número de chamada | Um número de chamada de biblioteca para localização na estante. *Opcional.* |
| Código de barras | O código de barras do seu exemplar. *Opcional.* |
| Número próprio | Um número seu para este exemplar, como um número de inventário ou de registro. *Opcional.* |

## Série

| Campo | Descrição |
|-------|-----------|
| Série | A série à qual o livro pertence, se houver. *Opcional.* |
| Número da série | A posição deste livro dentro da série (ex.: "3" ou "3.5"). *Opcional.* |

## Seu exemplar

| Campo | Descrição |
|-------|-----------|
| Cópias | O número de cópias físicas que você possui. O padrão é 1. |
| Condição | A condição física do seu exemplar: Ótimo, Muito bom, Bom, Regular, Ruim, etc. *Opcional.* |
| Estado da capa | O estado da capa ou da sobrecapa, que pode ser diferente do estado do livro. *Opcional.* |
| Localização | A prateleira, sala ou local de armazenamento onde este exemplar está guardado. *Opcional.* |
| Proprietário | Quem possui este exemplar (útil para coleções compartilhadas). *Opcional.* |
| Autografado | Se este é um exemplar autografado. |
| Esgotado | Se o livro está marcado como esgotado. |

## Acompanhamento de leitura

| Campo | Descrição |
|-------|-----------|
| Status | Seu status de leitura: Para ler, Lendo, Lido, Abandonado, etc. *Opcional.* |
| Número de leituras | Quantas vezes você leu este livro. |
| Última leitura | A data em que você terminou de ler este livro pela última vez. *Opcional.* |
| Avaliação | Sua avaliação pessoal. *Opcional.* |
| Favorito | Se este livro está marcado como favorito. |
| Nível de leitura | O nível de leitura pretendido (idade ou série). *Opcional.* |
| Nível Lexile | A medida Lexile do livro, mantida como foi escrita (por exemplo "710L" ou "AD590L"). *Opcional.* |

## Compra e valor

| Campo | Descrição |
|-------|-----------|
| Preço de compra | O preço que você pagou por este exemplar. *Opcional.* |
| Moeda de compra | A moeda do preço de compra (ex.: BRL, USD, EUR). *Opcional.* |
| Local de compra | Onde você comprou o livro. *Opcional.* |
| Data de compra | A data em que você comprou o livro. *Opcional.* |
| Preço de tabela | O preço de venda recomendado pela editora. *Opcional.* |
| Moeda do preço de tabela | A moeda do preço de tabela. *Opcional.* |
| Valor do exemplar | O valor monetário estimado deste exemplar (ex.: para fins de seguro). *Opcional.* |
| Data de avaliação | A data em que o valor foi estimado. *Opcional.* |
| Preço de venda | O preço pelo qual você vendeu este exemplar, com sua moeda. *Opcional.* |
| Data de venda | A data em que você vendeu este exemplar. *Opcional.* |
| Comprador aguardando | Se alguém está esperando para comprar este exemplar. |
| Amazon novo, usado, colecionável | O preço e o número de ofertas da Amazon para um exemplar novo, usado e colecionável, como uma pesquisa ou a importação os encontrou por último. *Opcional.* |
| Classificação de vendas | A posição do livro no ranking de vendas da Amazon. *Opcional.* |

Um preço é mostrado com o número de casas decimais da sua moeda: duas para SEK, USD ou EUR, nenhuma para JPY, três para BHD, e duas quando não tem moeda. O campo de moeda ao lado de cada preço aceita um código ISO 4217, escolhido na lista ou digitado; um preço novo recebe a moeda padrão da sua biblioteca, que você define em **Configurações > Geral**.

## Descrição e notas

| Campo | Descrição |
|-------|-----------|
| Palavras-chave | Etiquetas de texto livre para uso próprio. *Opcional.* |
| Comentários | Suas anotações pessoais sobre este livro. *Opcional.* |
| Informações do livro | Uma descrição estendida ou sinopse. *Opcional.* |
| Dimensões | Dimensões físicas do livro (ex.: "24 × 16 × 3 cm"). *Opcional.* |
| Peso | O peso físico do livro, na unidade escolhida ao lado (onças, libras, gramas ou quilogramas). *Opcional.* |

## Campos de sistema e origem

| Campo | Descrição |
|-------|-----------|
| Fonte | A origem do registro de catálogo (ex.: Importado, Manual, Pesquisa por ISBN). *Opcional.* |
| Link de mídia | Uma URL para mídias relacionadas ou a página da editora para este livro. *Opcional.* |
| Categorias | As categorias às quais este livro pertence (ex.: Ficção, Quadrinhos), marcadas na aba Detalhes. A própria lista é mantida em Gerenciar Listas. |
| Adicionado | A data e hora em que este registro foi criado no BookDB. Definido automaticamente. |
| Atualizado | A data e hora da última modificação. Atualizado automaticamente ao salvar. Um livro importado mantém a data em que o Readerware o atualizou pela última vez. |

## Conteúdo

Os volumes e capítulos de um livro, como o Readerware os guardou, são mostrados somente para leitura na aba **Conteúdo** da janela **Detalhes Completos** do livro: o título de cada volume, e o título, as pessoas, a avaliação, o favorito, o número de leituras, os comentários e o link de cada capítulo.
