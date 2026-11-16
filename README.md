# 🏛️ Cartório Suite

**Registro Civil das Pessoas Naturais · Betim/MG**

Um único programa para Windows que junta as ferramentas do cartório, cada uma em uma aba:

| Aba | O que faz |
|---|---|
| 📑 **Conferência de Mandados** (abre primeiro) | Lê os PDFs do processo e confere os itens para **averbar divórcio** e **registrar interdição**, mostrando onde encontrou cada um e gerando o PDF grifado. Funciona sem internet. |
| 📖 **Certidão de Inteiro Teor** | Lê as fotos **ou o PDF** do livro (OCR no computador, Google Gemini, ChatGPT ou Claude), monta o texto da certidão e exporta o `.docx` no modelo do cartório. No PDF do livro (ex.: folhas 150 a 200) dá para **escolher a folha** desejada (ex.: 151, frente e verso). |

As duas abas seguem o mesmo visual: mesmas cores, fonte Segoe UI e cantos arredondados.

Antes eram dois programas separados, nos repositórios `Inteiro-Teor` e `CartorioBetim`.

## Como baixar

1. Abra a aba **Actions** deste repositório e clique na última execução com ✅.
2. Em **Artifacts**, baixe **CartorioSuite-win-x64** e descompacte.
3. Abra o **`CartorioSuite.exe`**. Não precisa instalar nada (nem o .NET).

Quando houver uma versão marcada (tag `v*`), o `.exe` também fica anexado em **Releases**.

> Para abrir PDFs direto na Conferência, use **Abrir com… → CartorioSuite.exe** no PDF. O programa já abre na aba certa.

## Privacidade

- **Conferência de Mandados:** nada sai do computador. O OCR de PDFs escaneados usa o reconhecimento de texto do próprio Windows.
- **Certidão de Inteiro Teor:** a leitura "Neste computador" também não envia nada. Gemini e ChatGPT só são usados se configurados (veja o aviso de LGPD nas Configurações).

## Para quem for mexer no código

```
src/
  CertidaoInteiroTeor.App/    janela principal (WPF) com as abas → gera CartorioSuite.exe
  CertidaoInteiroTeor.Core/   OCR, IA online, formatação e exportação .docx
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
