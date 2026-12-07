# 🏛️ Cartório Suite

**Registro Civil das Pessoas Naturais · Betim/MG**

Um único programa para Windows que junta as ferramentas do cartório, cada uma em uma aba:

| Aba | O que faz |
|---|---|
| 📑 **Conferência de Mandados** (abre primeiro) | Lê os PDFs do processo e confere os itens para **averbar divórcio** e **registrar interdição**, mostrando onde encontrou cada um e gerando o PDF grifado. Funciona sem internet. |
| 🏷️ **Etiquetas** | Monta os comunicados de averbação (casamento, óbito, CPF, divórcio, interdição, união estável…) no formato do arquivo modelo do cartório — Arial 8, coluna de 5,6 cm na folha A4 — junta vários na mesma folha e imprime em qualquer impressora instalada no Windows, inclusive as da rede. Também salva no Word. Os modelos de texto podem ser editados e criados no próprio programa. Com **Ler PDF** (ou arrastando o PDF para a aba), o programa lê o comunicado/mandado/certidão, escolhe o tipo e já preenche a etiqueta — sem internet. |
| 📖 **Certidão de Inteiro Teor** | Lê as fotos **ou o PDF** do livro (OCR no computador, Google Gemini, ChatGPT ou Claude), monta o texto da certidão e exporta o `.docx` no modelo do cartório. No PDF do livro (ex.: folhas 150 a 200) dá para **escolher a folha** desejada (ex.: 151, frente e verso). |

As abas seguem o mesmo visual: mesmas cores, fonte Segoe UI e cantos arredondados.

Antes eram dois programas separados, nos repositórios `Inteiro-Teor` e `CartorioBetim`.

## Como baixar

1. Abra a aba **Actions** deste repositório e clique na última execução com ✅.
2. Em **Artifacts**, baixe **CartorioSuite-win-x64** e descompacte.
3. Abra o **`CartorioSuite.exe`**. Não precisa instalar nada (nem o .NET).

O `.exe` também fica anexado em **Releases**: cada mudança no `main` vira uma versão nova (`v2.2.<número do build>`). Esse é o caminho mais garantido: não depende da cota de armazenamento das Actions.

### Atualização automática

Ao abrir, o programa consulta a última versão em Releases. Se houver uma mais nova, aparece o botão **“Atualizar para 2.2.x”** no alto da janela: ele baixa o `.exe` novo, troca o arquivo e abre o programa de novo. Configurações, modelos de etiqueta e impressoras ficam em `%APPDATA%` e não mudam.

- Repositório **público**: não precisa de nada.
- Repositório **privado**: em *Configurações → Atualizações*, informe um token do GitHub só de leitura (*Fine-grained token*, acesso só ao RepoCart, *Contents: Read-only*). Ele fica criptografado para o usuário do Windows.
- O `.exe` precisa estar numa pasta em que o usuário possa gravar (Documentos, Área de Trabalho…), não em `C:\Program Files`.
- Para mudar a versão principal (ex.: 2.3), altere `<Version>` em `CertidaoInteiroTeor.App.csproj`; o último número é o do build.

> Para abrir PDFs direto na Conferência, use **Abrir com… → CartorioSuite.exe** no PDF. O programa já abre na aba certa.

## Etiquetas: a partir de um PDF

Clique em **Ler PDF** (ou arraste o PDF/foto para a aba Etiquetas). O programa lê o texto (PDF escaneado também, pelo OCR do Windows, sem internet), descobre o tipo de comunicado — óbito, casamento, divórcio, interdição, CPF, união estável… — e preenche nomes, datas, livro/folha/termo (também pela matrícula), cartório, CPF e processo. Nos mandados de divórcio e interdição usa o mesmo motor da Conferência de Mandados. Um aviso mostra o que não foi encontrado: complete e **sempre confira com o documento** antes de imprimir.

**Comunicações da CRC Nacional:** o PDF de *Impressão e Cumprimento em Lote de Comunicações Civis Recebidas* (sistema.registrocivil.org.br) é lido inteiro: cada comunicação vira uma etiqueta na folha. O programa sabe quem é o registrado deste cartório (“Ela/Ele registrada nesse registro civil…”), quem mudou de nome, o livro/folha/termo do assento (“livro B número 0101, folhas 183F” → `L: 101 B F: 183`) e o cartório de origem. O aviso lista, para cada etiqueta, o código da comunicação e **onde anotar** (livro, folha e termo do nascimento neste cartório).

## Etiquetas: impressora da rede

A aba usa as impressoras **instaladas no Windows**. Para usar uma impressora da rede sem saber o IP:

1. Clique no botão de impressora com **+** ao lado da lista: o Windows procura sozinho as impressoras da rede.
2. Escolha a impressora, conclua e clique em **atualizar a lista**.
3. Se ela não aparecer, use **"A impressora que eu quero não está na lista"** e digite `\\NOME-DO-COMPUTADOR\NOME-DA-IMPRESSORA` (impressora compartilhada por outro computador).

Se a etiqueta sair um pouco fora do lugar em alguma impressora, abra **Posição na folha** e ajuste os milímetros: o ajuste fica guardado para cada impressora. Ali também dá para começar a imprimir mais abaixo, para reaproveitar uma folha já usada.

Os modelos de comunicado ficam no programa; os alterados ou criados no botão ✏️/➕ são guardados em `%APPDATA%\CertidaoInteiroTeor\etiquetas.json`, junto com a folha em montagem e a última impressora usada.

## Privacidade

- **Conferência de Mandados:** nada sai do computador. O OCR de PDFs escaneados usa o reconhecimento de texto do próprio Windows.
- **Certidão de Inteiro Teor:** a leitura "Neste computador" também não envia nada. Gemini e ChatGPT só são usados se configurados (veja o aviso de LGPD nas Configurações).

## Para quem for mexer no código

```
src/
  CertidaoInteiroTeor.App/    janela principal (WPF) com as abas → gera CartorioSuite.exe
  CertidaoInteiroTeor.Core/   OCR, IA online, formatação e exportação .docx
    Etiquetas/                modelos dos comunicados, folha .docx e configurações da aba Etiquetas
  ConferenciaMandado/         Conferência de Mandados (Windows Forms, exibida dentro da aba)
    Engine/*.js               regras de conferência (divórcio, interdição), executadas pelo Jint
tests/
  CertidaoInteiroTeor.Tests/  testes xUnit
  ConferenciaMandado/         amostras + Harness (linha de comando que roda o motor de regras)
docs/conferencia/             imagens e o manual original da Conferência
```

- .NET 8, alvo `net8.0-windows10.0.19041.0` (o OCR e a leitura de PDF do Windows exigem Windows 10 ou superior).
- Compilar: `dotnet build CartorioSuite.sln -c Release` (compila também em Linux/macOS, mas só roda no Windows).
- Testar o motor da Conferência: `dotnet run --project tests/ConferenciaMandado/Harness -- tests/ConferenciaMandado/amostras/1-completo.txt`
- O build oficial (testes, autoteste, `.exe` único e capturas de tela) roda no GitHub Actions em `windows-latest`.

As configurações de cada ferramenta continuam nos mesmos lugares de antes: as da Certidão em `%APPDATA%\CertidaoInteiroTeor` e o tipo de conferência no Registro do Windows. Quem já usava não perde nada.
