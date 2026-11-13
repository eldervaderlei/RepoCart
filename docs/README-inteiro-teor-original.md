# Certidão de Inteiro Teor

Aplicativo para Windows 10/11 que gera o texto da **certidão de inteiro teor** a partir de fotos das
páginas do livro de registro (nascimento, casamento, óbito). Foi feito para o Cartório de Registro
Civil das Pessoas Naturais de Betim/MG.

O texto é lido **no próprio computador**, por reconhecimento óptico de caracteres (OCR) com **dois
motores gratuitos trabalhando juntos**:

- o **PaddleOCR** acha cada linha do livro, mesmo inclinada ou curva perto da lombada;
- cada linha é endireitada e lida pelo **Tesseract** e pelo **PaddleOCR**. Onde os dois concordam, a
  palavra é aceita; onde discordam, vale a leitura mais segura. Se nenhum dos dois tiver segurança,
  a palavra vira **[ilegível]**.

Com isso:

- **não precisa de chave, conta nem internet**;
- não tem custo por uso;
- as fotos não saem do computador.

O escrevente confere o texto lado a lado com a foto e depois copia o texto ou exporta um `.docx`.

---

## 1. Instalação

O programa é **um único arquivo `CertidaoInteiroTeor.exe`**: não é preciso instalar nada, nem o .NET.

1. Baixe o `CertidaoInteiroTeor.exe`, por um destes caminhos:
   - na página **Releases** do repositório, onde ficam as versões numeradas;
   - na aba **Actions** → execução mais recente do *Build* → artefato `CertidaoInteiroTeor-win-x64`,
     que vem num `.zip`.
2. Copie o arquivo para uma pasta, por exemplo `C:\Programas\CertidaoInteiroTeor\`, e crie um atalho
   na área de trabalho.
3. Se o Windows SmartScreen avisar que o aplicativo não é reconhecido, clique em
   **Mais informações → Executar assim mesmo**. O aviso aparece porque o executável não tem
   assinatura digital.

Na primeira leitura, o programa prepara o motor de OCR em `%LOCALAPPDATA%\CertidaoInteiroTeor\ocr\`
(cerca de 30 MB). Essa pasta só guarda o motor e o idioma, sem nenhum dado de certidão.

## 2. Uso

### Passo 1: fotos

1. Arraste as fotos da página para a janela, ou clique em **Escolher fotos**.
   - Formatos aceitos: JPG, PNG e HEIC (iPhone).
   - Se o termo continua no verso, adicione a frente e o verso. A ordem é a dos números nas
     miniaturas. Para mudar a ordem, clique com o botão direito numa miniatura e escolha
     **Mover para antes/depois**.
   - Foto deitada: use o botão **↻**.
2. **Marcar área** (opcional, mas melhora muito o resultado):
   1. Ligue **Marcar área**.
   2. Arraste um retângulo sobre o texto do termo.
   3. Se houver averbações ou anotações à margem, marque uma área para cada uma, na ordem. A
      primeira área marcada é sempre o **Termo**; as seguintes são **Averbação 1, 2…**.
   - Para apagar uma área, clique nela com o botão direito.
   - Sem nenhuma área marcada, o programa lê a página inteira e tenta descartar sozinho a página
     vizinha, o número da folha e a coluna lateral.
3. Clique em **Ler texto da foto** (Ctrl+Enter). A leitura leva de alguns segundos a cerca de 1 minuto
   por foto, conforme o computador.

### Passo 2: conferir

- **Livro / Folha / Termo**: o programa compara a linha do cabeçalho, a **MATRÍCULA** e o número do
  termo na vertical. O campo só é preenchido quando essas leituras concordam; se não concordarem,
  fica **vazio para você digitar**, porque é mais seguro do que arriscar um número errado.
  **Confira sempre.** O que você digitar nesses campos atualiza a linha
  "Livro: X Folha: Y Termo: Z" no texto.
- **[ilegível]**: marca as palavras que o OCR não leu com segurança. Um aviso amarelo mostra quantas
  existem. Confira esses trechos na foto e complete.
- **Confira tudo palavra por palavra.** O OCR pode trocar letras ("Avós" por "AvÓs", "l" por "1"),
  principalmente com rubricas por cima, sombra ou foto tremida.
- Zoom da foto:
  - **Ctrl + roda do mouse** aproxima e afasta;
  - arrastar move a foto;
  - **duplo clique** alterna entre o tamanho real e a foto inteira na janela.
- O texto é editável. Corrija diretamente no campo.

### Passo 3: usar o texto

- **Remover barras ( / e // )**: remove as barras de preenchimento do livro (` / ` e ` // `),
  corrige espaços duplos e troca ` , ` por `, `. Barras de datas (`12/05/1980`) não são tocadas.
- **Copiar texto**: copia a DESCRIÇÃO em um parágrafo só, pronta para colar no sistema.
- **Exportar .docx** (Ctrl+S): abre **Dados da certidão** e gera o documento **no modelo do
  cartório**, na mesma ordem e formatação dos modelos:
  1. título "CERTIDÃO EM INTEIRO TEOR DE NASCIMENTO/CASAMENTO/ÓBITO";
  2. NOME – CPF (dois nomes no casamento);
  3. Matrícula;
  4. DESCRIÇÃO na caixa com borda;
  5. bloco de assinatura.

  O **tipo** é escolhido automaticamente pela matrícula, e a **data** vem com a de hoje. O selo não
  entra no documento.
- **Nova certidão**: descarta as fotos e o texto da memória.

### Matrícula

O app procura a MATRÍCULA na página e **confere os dígitos verificadores** (módulo 11). Quando ela
confere, o app preenche a partir dela:

- Livro, Folha e Termo;
- o tipo (A = nascimento, B = casamento, C = óbito).

Se o OCR errou **um** dígito do termo e o número do termo lido no cabeçalho confirma, a matrícula é
corrigida. Sem essa confirmação, nada é "consertado" no escuro. Na janela **Dados da certidão**, a
matrícula é conferida enquanto você digita.

### Estrutura do texto gerado

Como nos modelos do cartório, tudo sai em **um parágrafo só**:

```
CERTIFICO, revendo os arquivos deste Serviço Registral a meu cargo, que, sob a matrícula acima,
consta o registro do teor seguinte: Livro: 152 -B Folha: 087 Termo: 45678 Aos onze(11) de junho
... (termo) ... (averbações, se houver) ... Era o que continha o referido termo, o qual fielmente
transcrevo, do que dou fé. O requerimento solicitando a certidão fica arquivado neste Serviço Registral.//
```

### Regras aplicadas automaticamente

- O texto é transcrito **como está no livro**: nada é corrigido ("Asevedo", "Entre Rio de Minas" e
  "MG MG" ficam como estão).
- Linhas de **MATRÍCULA** e de **Selo Eletrônico** são descartadas.
- Também são descartados números soltos (folha no canto, termo na vertical) e rabiscos curtos.
- As linhas do livro são juntadas num único parágrafo. Palavra hifenizada na quebra de linha é
  reunida ("decla-" + "rante" = "declarante").
- As barras "/" e "//" são mantidas. Elas só são removidas com o botão **Remover barras**.
- O que os motores não leram com segurança, ou leram de formas diferentes sem certeza, vira
  **[ilegível]**. O programa nunca "adivinha".

### Dicas para fotos melhores

- **Use a foto ORIGINAL da câmera.** O WhatsApp reduz a foto para ~1600 px e comprime, e a leitura
  piora muito. Para passar do celular para o computador, use cabo USB, Google Fotos/Drive ou e-mail;
  no WhatsApp, envie como **Documento**, não como foto. O app avisa quando a foto chega pequena.
- Preto e branco ou PDF **não** ajudam: o app já trata a imagem, e testes com fotos reais mostraram
  que deixar preto e branco piora a leitura.

- Fotografe de cima, com a página reta, boa luz e sem sombra da mão ou do celular.
- Não use zoom digital: aproxime o celular. A foto deve ficar nítida ao ampliar.
- Prefira enquadrar só a página do termo. Se a vizinha aparecer, use **Marcar área**.

## 3. Leitura por IA online (opcional)

Em **Configurações → Leitura do texto** dá para trocar o leitor local por uma IA online, que lê
melhor fotos difíceis (curvas, tortas, com rubricas) e recebe as mesmas regras de transcrição
literal. A etiqueta no topo da janela mostra qual leitor está ativo: verde para o leitor local e
laranja para a IA online.

Mesmo com IA online, a matrícula continua sendo conferida pelos dígitos verificadores, e o texto
deve ser conferido palavra por palavra.

### 3.1 Google Gemini (grátis)

1. Entre em <https://aistudio.google.com> com uma conta Google e clique em **Get API key** →
   **Create API key**. Não pede cartão.
2. No app, abra **Configurações**, escolha **Google Gemini**, cole a chave e clique em **Testar**.
3. Deixe o modelo `gemini-flash-latest`, que sempre aponta para o mais recente, e clique em
   **Salvar**.

O Google desativa modelos antigos de tempos em tempos. Se o modelo configurado deixar de existir, o
app escolhe sozinho o melhor modelo disponível para a chave, salva a escolha e continua a leitura
(o mesmo vale para o ChatGPT).

O plano grátis tem **limite de leituras por minuto e por dia**. Se aparecer "Limite de uso do Gemini
atingido", espere um pouco ou use o leitor local.

> ⚠️ **LGPD:** as fotos (nomes, CPFs, filiação) **são enviadas ao Google**. No **plano gratuito**, o
> Google pode usar o conteúdo para melhorar os produtos dele, e pessoas podem revisá-lo. Confirme com
> o responsável pela LGPD do cartório antes de usar.

### 3.2 ChatGPT (pago)

Usa a API da OpenAI.

**Custo:** a API da OpenAI **não tem plano grátis** e é separada da assinatura do ChatGPT (o
ChatGPT Plus não vale para a API).

- Funciona com **créditos pré-pagos**: você coloca um valor e cada leitura desconta alguns centavos.
- **Sem créditos, nada é cobrado**: a leitura só dá o erro "conta sem créditos".
- Para não ter surpresa, deixe a **recarga automática desligada** em
  platform.openai.com → Settings → Billing.

Como ativar:

1. Entre em <https://platform.openai.com>, vá em **API keys** → **Create new secret key** e copie a
   chave (começa com `sk-`).
2. Em **Settings → Billing**, adicione créditos.
3. No app, abra **Configurações**, escolha **ChatGPT**, cole a chave e clique em **Testar**. O teste
   confere a chave e lista os modelos da sua conta, sem gastar créditos.
4. Escolha o modelo e clique em **Salvar**:
   - `gpt-4.1-mini`: mais barato;
   - `gpt-4.1`: mais preciso.

A chave fica criptografada com DPAPI só para o seu usuário do Windows, em
`%APPDATA%\CertidaoInteiroTeor\openai.key`.

> ⚠️ **LGPD:** com o ChatGPT, as fotos (nomes, CPFs, filiação) **são enviadas à OpenAI** (EUA).
> Pela política da API, o conteúdo não é usado para treinar modelos, mas pode ficar guardado por até
> 30 dias para monitoramento de abuso. Confirme com o responsável pela LGPD do cartório antes de usar.

## 4. Configurações

Abra pelo botão **Configurações**, no canto superior direito. Elas ficam salvas em
`%APPDATA%\CertidaoInteiroTeor\config.json`.

| Opção | Padrão | Observação |
|---|---|---|
| Texto de abertura | texto do cartório | **Restaurar padrão** volta ao original. |
| Texto de fechamento | texto do cartório | Idem. |
| Rigor para marcar [ilegível] | 45 | Valor mais alto marca mais palavras para conferir. Valor mais baixo marca menos, mas deixa passar mais erros do OCR. |
| Remover barras ligado ao abrir | ligado | |

## 5. Privacidade (LGPD)

- Com o leitor padrão, **tudo é processado no computador** e nenhuma foto ou texto é enviado para a
  internet. Com o **Google Gemini** ou o **ChatGPT** ligados (opcional), as fotos são enviadas ao Google ou à OpenAI (veja a seção 3).
- **Nada é gravado em disco**: nem fotos, nem textos. A única exceção é quando o usuário clica em
  *Exportar .docx*.
- **Não há logs** com conteúdo das certidões.
- Arquivos que o programa grava:
  - `%APPDATA%\CertidaoInteiroTeor\config.json` (preferências);
  - `%LOCALAPPDATA%\CertidaoInteiroTeor\ocr\` (motor de OCR).

  Nenhum deles tem dados de registro.

## 6. Problemas comuns

| Situação | O que fazer |
|---|---|
| Muitos **[ilegível]** ou letras trocadas | Tire a foto de novo, com mais luz e de frente. Use **Marcar área** só no texto do termo. |
| Entrou texto da página vizinha | Use **Marcar área** em volta do termo. |
| Livro/Folha/Termo vazios | O OCR não achou esses dados. Digite-os nos campos. |
| *O leitor de texto (OCR) não pôde ser iniciado* | Instale o *Microsoft Visual C++ Redistributable (x64)* do site da Microsoft e reinicie o programa. |
| Leitura muito lenta | Normal em computadores antigos (até ~1 min por foto). Marcar a área deixa a leitura mais rápida. |
| O primeiro parágrafo saiu ruim ou faltando | A parte de cima da página costuma ficar curva e menor na foto. Fotografe mais de cima e mais perto, ou tire uma foto só da metade de cima. |
| *Chave do Google Gemini inválida* / *Limite de uso do Gemini atingido* | Confira a chave em Configurações → Testar. O plano grátis tem limite por minuto e por dia: espere, ou use o leitor local. |
| *Chave da API da OpenAI inválida* / *conta sem créditos* | Confira a chave em Configurações → Testar e os créditos em platform.openai.com → Billing. Ou volte para o leitor local. |
| Windows avisa que o aplicativo não é reconhecido | Clique em **Mais informações → Executar assim mesmo**. |

## 7. Para desenvolvedores

Requisitos: SDK do .NET 8.

Para rodar os testes de OCR no Linux, instale os pacotes do Tesseract:

```bash
sudo apt-get install tesseract-ocr libleptonica-dev
```

```bash
dotnet test tests/CertidaoInteiroTeor.Tests
```

```bash
dotnet publish src/CertidaoInteiroTeor.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

Modos especiais do executável:

- `CertidaoInteiroTeor.exe --selftest`: testa imagem, OCR e docx e retorna o código de saída 0 se
  tudo funcionar.
- `CertidaoInteiroTeor.exe --screenshot <pasta>`: abre com a página de demonstração (fictícia), lê o
  texto e salva capturas das telas. O CI usa esse modo para revisar o visual.

O **GitHub Actions** (`.github/workflows/build.yml`) roda no Windows a cada push:

1. testes;
2. cópia do runtime do Visual C++ para dentro do `.exe`;
3. publicação do `.exe`;
4. autoteste;
5. capturas de tela (artefato `capturas-de-tela`).

Uma tag `v*` (por exemplo, `git tag v1.1.0 && git push --tags`) anexa o `.exe` a uma Release.

### Estrutura

```
src/
  CertidaoInteiroTeor.Core/        lógica, sem interface (net8.0, testável em qualquer SO)
    Ocr/
      LeitorHibrido.cs             PaddleOCR acha as linhas → linha endireitada → Tesseract + PaddleOCR → combinação
      OcrRuntime.cs                extrai os modelos embutidos e carrega as DLLs nativas
      por.traineddata              modelo português do Tesseract (tessdata_best, Apache-2.0)
    Services/
      TermoTextBuilder.cs          regras do termo sobre o resultado do OCR
      TextFormatter.cs             remoção de barras e montagem da certidão
      ImagePreprocessor.cs         EXIF, HEIC→JPG, redimensionamento (Magick.NET)
      DocxExporter.cs              .docx (DocumentFormat.OpenXml)
      ConfigService.cs             config.json
  CertidaoInteiroTeor.App/         interface WPF (WPF-UI, estilo Windows 11)
    Views/  Controls/  ViewModels/  Converters/
tests/
  CertidaoInteiroTeor.Tests/       xUnit: barras, regras do termo, OCR de ponta a ponta, docx, imagens
  tools/gerar_amostra.py           gera a página sintética (dados fictícios) usada nos testes
```

Bibliotecas usadas:
[Tesseract](https://www.nuget.org/packages/Tesseract) (Apache-2.0),
[RapidOcrNet](https://www.nuget.org/packages/RapidOcrNet) com os modelos PaddleOCR PP-OCRv5 latinos (Apache-2.0),
ONNX Runtime (MIT), SkiaSharp (MIT),
[WPF-UI](https://www.nuget.org/packages/WPF-UI) (MIT),
[Magick.NET](https://www.nuget.org/packages/Magick.NET-Q8-AnyCPU) (Apache-2.0) e
[DocumentFormat.OpenXml](https://www.nuget.org/packages/DocumentFormat.OpenXml) (MIT).
