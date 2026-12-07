# Gera amostras/crc-lote-comunicacoes.pdf: imitação (com dados fictícios) do PDF que a CRC Nacional
# imprime em "Impressão e Cumprimento em Lote de Comunicações Civis Recebidas".
import glob, textwrap
from reportlab.lib.pagesizes import A4
from reportlab.pdfgen import canvas
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
fonte = (glob.glob('/usr/share/fonts/**/DejaVuSans.ttf', recursive=True) or glob.glob('/usr/share/fonts/**/*.ttf', recursive=True))[0]
pdfmetrics.registerFont(TTFont('F', fonte))

comunicacoes = [
    (["Comunicação de Casamento Civil", "Embu das Artes (acervo recolhido CNS 147199) - SP", "Ao Betim - MG", "Código da comunicação: 39340001"],
     ["Aos 28/02/2009 no livro B número 0101, folhas 183F, termo 0029573 foi lavrado o assento de casamento civil de: PEDRO FICTICIO DOS SANTOS, o qual continuou com o mesmo nome, e ANA EXEMPLO DOS SANTOS, a qual continuou com o mesmo nome.",
      "Ela registrada nesse registro civil no livro A número 41, às folhas 283, sob número 28156, filha de JOSÉ EXEMPLO DOS SANTOS e MARIA EXEMPLO SANTOS, nascida aos 16/09/1971.",
      "OBSERVAÇÕES: 2°CASAMENTO"],
     ["Embu das Artes - SP, 21/10/2026", "Operador: Fulana de Tal"]),
    (["Comunicação de Casamento Civil", "Belo Horizonte - MG", "Ao Betim - MG", "Código da comunicação: 39340002"],
     ["Aos 05/09/2026 no livro B Auxiliar número 0031, folhas 097V, termo 0011653 foi lavrado o assento de casamento civil de: JOAO TESTE DA SILVA, o qual continuou com o mesmo nome, e CLARA MODELO PEREIRA, a qual passou a se chamar CLARA MODELO PEREIRA DA SILVA.",
      "Ele registrado nesse registro civil no livro A número 102, às folhas 15, sob número 54321, filho de PAI TESTE DA SILVA e MAE TESTE DA SILVA, nascido aos 01/01/1990."],
     ["Belo Horizonte - MG, 10/09/2026", "Operador: Beltrano de Tal"]),
    (["Comunicação de Óbito", "Contagem - MG", "Ao Betim - MG", "Código da comunicação: 39340003"],
     ["Aos 12/11/2026 no livro C número 0300, folhas 010, termo 0123456 foi lavrado o assento de óbito de: ANTONIO EXEMPLO FERREIRA, falecido aos 10/11/2026.",
      "Ele registrado nesse registro civil no livro A número 20, às folhas 5, sob número 7000, filho de PAI EXEMPLO FERREIRA e MAE EXEMPLO FERREIRA."],
     ["Contagem - MG, 12/11/2026", "Operador: Ciclano de Tal"]),
]

W, H = A4
c = canvas.Canvas('amostras/crc-lote-comunicacoes.pdf', pagesize=A4)
paginas = 2
pagina = 1
def cabecalho():
    c.setFont('F', 7); c.drawString(30, H - 20, "07/12/2026, 10:26")
    c.drawCentredString(W / 2, H - 20, "Impressão e Cumprimento em Lote de Comunicações Civis Recebidas")
    c.drawString(30, 20, "https://sistema.registrocivil.org.br/recebidas/comunicacao_imprimir_arquivar_lote.cfm?requestTimeout=1000")
    c.drawRightString(W - 30, 20, f"{pagina}/{paginas}")
cabecalho()
y = H - 70
for topo, corpo, fim in comunicacoes:
    if y < 330:
        c.showPage(); pagina += 1; cabecalho(); y = H - 70
    c.setFont('F', 11); c.drawCentredString(W / 2, y, topo[0]); y -= 20
    c.setFont('F', 9)
    for l in topo[1:]:
        c.drawCentredString(W / 2, y, l); y -= 13
    y -= 12
    for par in corpo:
        for l in textwrap.wrap(par, 112):
            c.drawString(40, y, l); y -= 12
        y -= 10
    y -= 20
    for l in fim:
        c.drawCentredString(W / 2, y, l); y -= 12
    y -= 40
c.save()
