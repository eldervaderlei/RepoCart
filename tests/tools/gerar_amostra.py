"""Gera uma foto SINTÉTICA de página de livro (dados fictícios) para os testes de OCR.

Simula: página inclinada, iluminação irregular, página vizinha, número da folha no canto,
coluna lateral com o número do termo na vertical, rubrica por cima e linhas de selo/matrícula.
Uso: python3 gerar_amostra.py saida.jpg
"""
import random
import sys

from PIL import Image, ImageDraw, ImageFilter, ImageFont

random.seed(7)
FONTE = "/usr/share/fonts/truetype/liberation/LiberationMono-Regular.ttf"
fonte = ImageFont.truetype(FONTE, 30)
fonte_pequena = ImageFont.truetype(FONTE, 24)

LINHAS = [
    "MATRÍCULA 012345 01 55 1990 2 00112 045 0021345 12",
    "Livro: B-112 Folha: 045 Termo: 21345",
    "Aos doze dias do mês de março do ano de mil novecentos e /",
    "noventa, nesta cidade de Betim, Estado de Minas Gerais, em //",
    "Cartório, compareceu JOSÉ CARLOS DE ASEVEDO, natural de Entre",
    "Rio de Minas, MG MG, residente na Rua das Acácias, 166 / ,",
    "Bairro Jardim, BETIM, MG // e declarou que no dia dez de /",
    "março de mil novecentos e noventa, às 08:15 horas, nasceu /",
    "uma criança do sexo feminino, que recebeu o nome de MARIA //",
    "APARECIDA DE ASEVEDO, filha do declarante e de ANA PAULA //",
    "FERREIRA DE ASEVEDO. Avós paternos: João de Asevedo e Rita /",
    "de Souza. Avós maternos: Pedro Ferreira e Lúcia Ferreira. //",
    "Selo Eletrônico nº ABC12345 Cód. Seg.: 1234.5678.9012.3456",
]

pagina = Image.new("L", (1500, 1300), 238)
d = ImageDraw.Draw(pagina)
y = 120
for linha in LINHAS:
    d.text((150, y), linha, font=fonte, fill=25)
    y += 62
d.text((1380, 40), "045", font=fonte_pequena, fill=40)  # número da folha
coluna = Image.new("L", (300, 40), 238)
ImageDraw.Draw(coluna).text((5, 5), "21345", font=fonte_pequena, fill=40)
pagina.paste(coluna.rotate(90, expand=True), (40, 400))  # termo na vertical
# rubrica por cima do texto
pts = [(900 + i * 9, 1000 + int(40 * __import__("math").sin(i / 3))) for i in range(50)]
d.line(pts, fill=60, width=5)

foto = Image.new("L", (1800, 1600), 90)  # mesa
vizinha = Image.new("L", (300, 1300), 230)
dv = ImageDraw.Draw(vizinha)
for i in range(18):
    dv.text((20, 100 + i * 60), "termo anterior xx", font=fonte_pequena, fill=40)
foto.paste(vizinha, (1600, 120))
foto.paste(pagina.rotate(1.8, expand=False, fillcolor=90), (80, 150))

# iluminação irregular
gradiente = Image.linear_gradient("L").resize(foto.size).point(lambda v: 255 - v // 3)
foto = Image.composite(foto, Image.new("L", foto.size, 0), gradiente)
foto = foto.filter(ImageFilter.GaussianBlur(0.8)).convert("RGB")
foto.save(sys.argv[1], quality=82)
