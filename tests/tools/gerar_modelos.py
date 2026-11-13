"""Gera os modelos .docx do app a partir de certidões reais do cartório, SEM dados pessoais.

Mantém layout, estilos, fontes e espaçamentos; troca o conteúdo por marcadores
({{TITULO}}, {{NOME}}, {{MATRICULA}}, {{DESCRICAO}}, {{DATA_LOCAL}}), remove o quadro do
selo/QR code e limpa os metadados.
Uso: python3 gerar_modelos.py nascimento.docx casamento.docx pasta_saida
"""
import sys
from docx import Document


def manter_primeiro_run(paragrafo, texto):
    runs = paragrafo.runs
    runs[0].text = texto
    for r in runs[1:]:
        r._element.getparent().remove(r._element)


def gerar(origem, destino):
    d = Document(origem)
    nomes = []
    estado = None
    for p in d.paragraphs:
        t = p.text.strip()
        if t.startswith("CERTIDÃO EM INTEIRO TEOR"):
            manter_primeiro_run(p, "{{TITULO}}"); estado = "titulo"
        elif t == "NOME":
            estado = "nomes"
        elif estado == "nomes" and t and "CPF" in t:
            nomes.append(p)
        elif t == "Matrícula":
            estado = "matricula"
        elif estado == "matricula" and t and t[0].isdigit():
            manter_primeiro_run(p, "{{MATRICULA}}"); estado = None
        elif t.startswith("MARIA ASSIS PINHO RESENDE") or "/20" in t and "MG" in t:
            runs = p.runs
            inicio = next(i for i, r in enumerate(runs) if r.text.strip() and (r.text.strip()[0].isdigit() or r.text.strip() == "BETIM"))
            runs[inicio].text = "{{DATA_LOCAL}}"
            for r in runs[inicio + 1:]:
                r._element.getparent().remove(r._element)

    manter_primeiro_run(nomes[0], "{{NOME}}")
    for p in nomes[1:]:
        p._element.getparent().remove(p._element)

    # Caixa da DESCRIÇÃO (1ª tabela): um parágrafo com o marcador.
    celula = d.tables[0].rows[0].cells[0]
    paragrafos = celula.paragraphs
    manter_primeiro_run(paragrafos[0], "{{DESCRICAO}}")
    for p in paragrafos[1:]:
        p._element.getparent().remove(p._element)

    # Remove o quadro do selo (2ª tabela) e o QR code.
    for t in d.tables[1:]:
        t._element.getparent().remove(t._element)
    for rid, rel in list(d.part.rels.items()):
        if "image" in rel.reltype:
            d.part.drop_rel(rid)

    cp = d.core_properties
    cp.author = ""; cp.last_modified_by = ""; cp.title = ""; cp.comments = ""; cp.revision = 1
    d.save(destino)


gerar(sys.argv[1], f"{sys.argv[3]}/modelo_nascimento.docx")
gerar(sys.argv[2], f"{sys.argv[3]}/modelo_casamento.docx")
