# 📑 Conferência de Mandados e Sentenças

**Registro Civil das Pessoas Naturais · Betim/MG**

Programa para Windows que lê os PDFs de um processo (sentença, mandado, termo, certidões…) e confere, item por item, se está tudo o que o cartório precisa para **averbar um divórcio** ou **registrar uma interdição**. Para cada item ele mostra se encontrou e o trecho do documento onde está.

<p align="center">
  <img src="docs/img/resultado-apto.png" alt="Resultado de uma conferência: apto para registro" width="760">
</p>

> ✅ **Funciona sem internet.** Tudo roda no próprio computador: o conteúdo dos documentos não é enviado para lugar nenhum e não fica salvo pelo programa.

---

## Sumário

- ⬇️ [Como baixar e abrir](#como-baixar-e-abrir)
- 🧭 [Como usar](#como-usar)
- ✅ [O que é conferido](#o-que-é-conferido)
- 🚦 [Como ler o resultado](#como-ler-o-resultado)
- 🔎 [Ver no documento e PDF grifado](#ver-no-documento-e-pdf-grifado)
- 📷 [PDF escaneado (papel)](#pdf-escaneado-papel)
- 🛠️ [Problemas comuns](#problemas-comuns)
- 👩‍💻 [Para quem for mexer no código](#para-quem-for-mexer-no-código)

---

## Como baixar e abrir

1. Baixe o arquivo **[`dist/Conferencia-de-Mandados.exe`](dist/Conferencia-de-Mandados.exe)**. Na página que abrir, clique em **Download**.
2. Copie o arquivo para uma pasta **do próprio computador**, por exemplo `C:\Conferencia\`.
3. Abra com dois cliques. **Não precisa instalar nada.**

| Requisito | |
|---|---|
| Sistema | Windows 10 ou Windows 11 |
| Instalação | Nenhuma. É um único arquivo `.exe` (usa o .NET Framework 4.8, que já vem no Windows) |
| Internet | Não precisa |

> **Na primeira vez**, o Windows pode mostrar *"O Windows protegeu o computador"*, porque o programa não tem assinatura digital. Clique em **Mais informações → Executar assim mesmo**.

---

## Como usar

<p align="center">
  <img src="docs/img/lista-de-arquivos.png" alt="Lista de arquivos antes de conferir" width="760">
</p>

1. **Adicione os arquivos do processo.** Arraste os PDFs para a janela ou clique em **Adicionar arquivos…**. Pode juntar quantos quiser (sentença, mandado, termo, certidões, petição inicial…) e remover algum da lista antes de conferir.
2. **Escolha o tipo:** *Divórcio* ou *Interdição (curatela)*. O programa lembra a última escolha.
3. Clique em **Conferir agora →**.

Também aceita foto ou escaneamento em imagem (JPG, PNG, TIFF, BMP).

---

## O que é conferido

### Divórcio

| # | Item | O que o programa procura |
|---|---|---|
| 1 | **Força de mandado** | "servirá como mandado", "mandado de averbação"… |
| 2 | **Nome que voltará a assinar** | Volta ao nome de solteiro(a), mantém o nome de casado(a) ou nenhum dos dois altera |
| 3 | **Divisão de bens** | Bens partilhados, "não há bens a partilhar" ou partilha posterior |
| 4 | **Trânsito em julgado** | Certidão de trânsito, com a data |
| – | *Justiça gratuita* | Só informativo |

### Interdição (curatela)

| # | Item | O que o programa procura |
|---|---|---|
| 1 | **Sentença** | A sentença precisa ter vindo junto. Não basta ser citada no mandado |
| 2 | **Decreta a interdição** | "decreto a interdição", "julgo procedente… curatela", "nomeio curador"… |
| 3 | **Motivo da interdição** | A doença física ou mental (Alzheimer, AVC, deficiência, CID…), na sentença, no mandado ou na petição inicial |
| 4 | **Força de mandado ou mandado do juiz** | Um dos dois |
| 5 | **Termo de curatela ou de compromisso** | Um dos dois. Exigido quando a sentença tem força de mandado |
| 6 | **Qualificação do curador** | Nome, nacionalidade, estado civil, profissão e endereço **em Betim**, procurados em todos os documentos |
| 7 | **Qualificação do interditado** | Os mesmos dados |
| 8 | **Certidão atualizada do interditado** | Certidão **do interditado**, emitida há **no máximo 90 dias**: de nascimento se for solteiro, de casamento se for casado, divorciado ou viúvo. Só conta a página que é a própria certidão do registro civil, e a data de juntada no PJe não vale como emissão |
| 9 | **Trânsito em julgado** | Certidão de trânsito, com a data |
| 10 | **Justiça gratuita** | Deferida no processo |
| 11 | **Assinatura eletrônica** | Só quando o documento é digital. No escaneado, confira no papel |

---

## Como ler o resultado

| Sinal | Significado |
|---|---|
| ✔ **Encontrado** | O item está no documento |
| **!** **Conferir** | Achou algo, mas precisa de um olhar humano (ex.: só aparece como providência futura) |
| ✘ **Não encontrado** / **Desatualizada** | Falta o item, ou a certidão passou dos 90 dias |
| – **Não se aplica** | O item não é exigido neste caso |
| ✔ **Conferido manualmente** | A pessoa conferiu e marcou "Conferi no documento e está correto" |

No topo aparece o resultado geral: **Apto para averbação/registro**, **Conferir antes** ou **Pendências encontradas**.

<p align="center">
  <img src="docs/img/resultado-pendencias.png" alt="Resultado com pendências" width="760">
</p>

Outros botões do resultado: **Copiar relatório**, **Imprimir relatório** e **Ver texto lido** (todo o texto que o programa leu dos documentos).

> ⚖️ A conferência é automática e serve de **apoio**. A qualificação do título e a decisão sobre o registro ou a averbação cabem ao Oficial e aos escreventes.

---

## Ver no documento e PDF grifado

**Ver no documento.** Cada item tem o botão **Ver no documento (pág. X)**. Dois cliques num trecho fazem o mesmo. O documento abre dentro do programa, já na página, com o trecho do item contornado. Dá para trocar de página e de arquivo, dar zoom e clicar em **✔ Conferi e está correto**.

<p align="center">
  <img src="docs/img/visualizador.png" alt="Visualizador com o trecho grifado" width="640">
</p>

**Baixar PDF grifado.** Salva uma cópia dos PDFs com os trechos encontrados marcados em cores, como um marca-texto. A legenda das cores aparece no fim do resultado. Com vários arquivos, dá para **juntar tudo num PDF só**, na ordem da lista, ou salvar um PDF grifado para cada arquivo. O arquivo original **não é alterado**.

<p align="center">
  <img src="docs/img/pdf-grifado.png" alt="Exemplo de PDF grifado" width="760">
</p>

---

## PDF escaneado (papel)

As páginas sem texto (escaneadas ou fotografadas) passam pelo **reconhecimento de texto (OCR) que já vem no Windows**. Leva cerca de 1 segundo por página.

- Confira nomes, números e datas no original, porque o OCR pode trocar letras. O programa avisa quando usou OCR.
- Se aparecer o aviso de que o OCR em português não está instalado:
  **Configurações → Hora e idioma → Idioma e região → Português (Brasil) → Opções de idioma → Reconhecimento óptico de caracteres → Baixar**.

---

## Problemas comuns

| Problema | Solução |
|---|---|
| "O Windows protegeu o computador" | **Mais informações → Executar assim mesmo** |
| Não consigo fixar na barra de tarefas | Copie o `.exe` para uma pasta do computador (não da rede/servidor), abra de lá e fixe. Se veio da internet: botão direito → **Propriedades → Desbloquear** |
| "O PDF está protegido por senha" | Salve uma cópia sem senha e adicione de novo |
| Item marcado errado | Use **Ver no documento** para conferir e marque **Conferi e está correto**. Se acontecer sempre, avise com o trecho (botão **Ver texto lido**) para ajustarmos as regras |

---

## Para quem for mexer no código

<details>
<summary><b>Como o programa é feito</b></summary>

- **Interface:** Windows Forms, .NET Framework 4.8. Um único `.exe`, com as bibliotecas embutidas (`src/Program.cs` carrega as DLLs de dentro do executável).
- **PDF com texto:** [PdfPig](https://github.com/UglyToad/PdfPig). A leitura guarda a posição de cada letra para poder grifar (`src/Leitura.cs`).
- **PDF escaneado / foto:** OCR do Windows (`Windows.Media.Ocr`) e desenho das páginas pelo próprio Windows (`Windows.Data.Pdf`), em `src/OcrWindows.cs`.
- **Regras de conferência:** em JavaScript, executado dentro do programa pelo [Jint](https://github.com/sebastienros/jint):
  - `src/Engine/divorcio.js`: regras do divórcio e funções básicas usadas por todos os tipos
  - `src/Engine/interdicao.js`: regras da interdição
- **PDF grifado:** anotações de destaque acrescentadas ao final do PDF original, sem alterar o conteúdo (`src/Grifo.cs`).
- **Visualizador:** `src/JanelaDocumento.cs`.

| Pasta | Conteúdo |
|---|---|
| `dist/` | Programa pronto (`.exe`) e `LEIA-ME.txt` |
| `src/` | Código-fonte |
| `tests/` | Exemplos **inventados** e programas de teste das regras |
| `docs/img/` | Imagens deste README (feitas com os exemplos inventados) |

</details>

<details>
<summary><b>Compilar</b></summary>

Precisa do .NET SDK 8 (compila também no Linux):

```bash
cd src
dotnet build -c Release
```

Gera `src/bin/Release/net48/ConferenciaMandado.exe`. Copie para `dist/Conferencia-de-Mandados.exe`.

</details>

<details>
<summary><b>Testar as regras</b></summary>

```bash
cd tests/Harness && dotnet build -c Release && cd ..

# divórcio: o resultado dentro do programa deve ser igual ao da versão em HTML (node)
dotnet Harness/bin/Release/net8.0/Harness.dll amostras/[0-9]*.txt
node node-ref.js amostras/[0-9]*.txt

# interdição (HOJE fixa a data usada para a validade da certidão)
HOJE=2026-11-03 TIPO=interdicao dotnet Harness/bin/Release/net8.0/Harness.dll amostras/int-*.txt

# um processo inteiro (todos os PDFs de uma pasta)
TIPO=interdicao dotnet Harness/bin/Release/net8.0/Harness.dll --caso pasta-do-processo
```

> 🔒 Documentos reais de partes **não** devem ser colocados no repositório. Use só os exemplos de `tests/amostras`.

</details>
