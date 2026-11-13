using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ConferenciaMandado
{
    static class Cores
    {
        // Mesma paleta da aba "Certidão de Inteiro Teor" (tema claro do WPF-UI, cor de destaque #1F4E79)
        public static readonly Color Fundo = Hex("#fafafa"), Papel = Hex("#ffffff"), Tinta = Hex("#1c1c1c"), Apagado = Hex("#616161"),
            Linha = Hex("#e5e5e5"), Suave = Hex("#f7f9fc"), Destaque = Hex("#183e60"), Destaque2 = Hex("#1f4e79"),
            Ok = Hex("#21734a"), OkFundo = Hex("#e6f3ea"), Aviso = Hex("#9a6400"), AvisoFundo = Hex("#fbf0d9"),
            Ruim = Hex("#a3302a"), RuimFundo = Hex("#f8e3e0"), Conferido = Hex("#1f4e79"), ConferidoFundo = Hex("#e6eef6"),
            Marca = Hex("#ffe58a");

        public static Color Hex(string h) => ColorTranslator.FromHtml(h);

        public static readonly Color Neutro = Hex("#7a7a7a"), NeutroFundo = Hex("#efefef");
        public static readonly Color BordaControle = Hex("#d1d1d1"), SobreBotao = Hex("#f3f6fa"), PressionadoBotao = Hex("#e6edf5");
        public const int Raio = 8; // cantos arredondados dos cartões, como na outra aba

        public static GraphicsPath Arredondado(RectangleF r, float raio)
        {
            var p = new GraphicsPath(); float d = Math.Min(raio * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        // Pinta o fundo do controle pai (os cantos fora do arredondado)
        public static void FundoDoPai(Control c, Graphics g)
        {
            Color cor = Fundo;
            for (var p = c.Parent; p != null; p = p.Parent) if (p.BackColor.A == 255) { cor = p.BackColor; break; }
            g.Clear(cor);
        }

        public static Color DoStatus(string st) => st == "ok" || st == "sim" ? Ok : st == "confirmed" ? Conferido : st == "missing" ? Ruim : st == "na" ? Neutro : Aviso;
        public static Color FundoDoStatus(string st) => st == "ok" || st == "sim" ? OkFundo : st == "confirmed" ? ConferidoFundo : st == "missing" ? RuimFundo : st == "na" ? NeutroFundo : AvisoFundo;
    }

    static class Escala
    {
        public static float K = 1f;
        public static int D(int px) => (int)Math.Round(px * K);
    }

    // Empilha os controles de cima para baixo, ocupando toda a largura, e ajusta a própria altura.
    class Pilha : Panel
    {
        public int Espaco = 8;
        public Pilha() { DoubleBuffered = true; }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int y = Padding.Top, w = Math.Max(10, ClientSize.Width - Padding.Horizontal);
            foreach (Control c in Controls)
            {
                if (!c.Visible) continue;
                int cw = w - c.Margin.Horizontal;
                int h = Altura(c, cw);
                c.SetBounds(Padding.Left + c.Margin.Left, y + c.Margin.Top, cw, h);
                if (c is Pilha || c is Cartao) h = c.Height;
                y += c.Margin.Vertical + h + Espaco;
            }
            int nova = Math.Max(0, y - Espaco) + Padding.Bottom;
            if (Height != nova) Height = nova;
        }

        internal static int Altura(Control c, int w)
        {
            if (c is Pilha || c is Cartao) { if (c.Width != w) c.Width = w; else c.PerformLayout(); return c.Height; }
            if (c is CaixaTrecho ct) return ct.AlturaConteudo;
            if (c is Legenda lg) return lg.AlturaPara(w);
            if (c is Label l)
                return TextRenderer.MeasureText(string.IsNullOrEmpty(l.Text) ? " " : l.Text, l.Font, new Size(w, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + l.Padding.Vertical;
            return c.Height;
        }

        public static void Relayout(Control c)
        {
            for (var p = c?.Parent; p != null; p = p.Parent) { if (p is Pilha || p is Cartao) p.PerformLayout(); else break; }
        }
    }

    // Cartão branco com borda; à esquerda, opcionalmente, um selo (✔ / ✘ / !).
    class Cartao : Panel
    {
        public readonly Pilha Corpo = new Pilha { Espaco = 6 };
        public Selo Selo;
        public Color Borda = Cores.Linha;
        public Color Faixa = Color.Empty; // faixa colorida na esquerda

        public Cartao(Selo selo = null)
        {
            DoubleBuffered = true; BackColor = Cores.Papel;
            Padding = new Padding(Escala.D(18), Escala.D(14), Escala.D(18), Escala.D(14));
            Corpo.BackColor = Color.Transparent;
            Selo = selo;
            if (selo != null) Controls.Add(selo);
            Controls.Add(Corpo);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int x = Padding.Left + (Faixa.IsEmpty ? 0 : Escala.D(4));
            int seloW = 0;
            if (Selo != null) { seloW = Selo.Width + Escala.D(14); Selo.Location = new Point(x, Padding.Top); }
            int w = Math.Max(10, ClientSize.Width - x - seloW - Padding.Right);
            Corpo.SetBounds(x + seloW, Padding.Top, w, Corpo.Height);
            Corpo.PerformLayout();
            int h = Math.Max(Corpo.Height, Selo?.Height ?? 0) + Padding.Vertical;
            if (Height != h) Height = h;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            Cores.FundoDoPai(this, g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var caminho = Cores.Arredondado(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Escala.D(Cores.Raio)))
            {
                using (var b = new SolidBrush(BackColor)) g.FillPath(b, caminho);
                if (!Faixa.IsEmpty)
                {
                    var clip = g.Clip; g.SetClip(caminho);
                    using (var b = new SolidBrush(Faixa)) g.FillRectangle(b, 0, 0, Escala.D(5), Height);
                    g.Clip = clip;
                }
                using (var p = new Pen(Borda)) g.DrawPath(p, caminho);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
    }

    // Círculo com ✔, ✘ ou ! desenhado (não depende de fonte)
    class Selo : Control
    {
        public string Tipo; // ok, missing, warn, confirmed
        public Selo(string tipo, int tam = 40)
        {
            Tipo = tipo; DoubleBuffered = true; SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Size = new Size(Escala.D(tam), Escala.D(tam));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            float w = Width - 1, h = Height - 1;
            using (var b = new SolidBrush(Cores.DoStatus(Tipo))) g.FillEllipse(b, 0, 0, w, h);
            using (var p = new Pen(Color.White, Math.Max(2.5f, w / 11f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (Tipo == "ok" || Tipo == "sim" || Tipo == "confirmed")
                    g.DrawLines(p, new[] { new PointF(w * .28f, h * .52f), new PointF(w * .44f, h * .68f), new PointF(w * .73f, h * .35f) });
                else if (Tipo == "na")
                    g.DrawLine(p, w * .32f, h / 2, w * .68f, h / 2);
                else if (Tipo == "missing")
                { g.DrawLine(p, w * .33f, h * .33f, w * .67f, h * .67f); g.DrawLine(p, w * .67f, h * .33f, w * .33f, h * .67f); }
                else
                { g.DrawLine(p, w / 2, h * .26f, w / 2, h * .58f); g.DrawLine(p, w / 2, h * .74f, w / 2, h * .745f); }
            }
        }
    }

    // Trecho do documento com a parte encontrada grifada; a altura se ajusta ao texto.
    class CaixaTrecho : RichTextBox
    {
        public int AlturaConteudo = 40;

        public CaixaTrecho()
        {
            ReadOnly = true; BorderStyle = BorderStyle.None; ScrollBars = RichTextBoxScrollBars.None; WordWrap = true;
            DetectUrls = false; BackColor = Cores.Suave; ForeColor = Cores.Tinta; TabStop = false; ShortcutsEnabled = true;
            Cursor = Cursors.IBeam;
            ContentsResized += (s, e) => Ajustar(e.NewRectangle.Height);
        }

        void Ajustar(int alturaTexto)
        {
            int h = alturaTexto + Escala.D(12);
            if (h != AlturaConteudo) { AlturaConteudo = h; Height = h; Pilha.Relayout(this); }
        }

        // segunda forma de medir (posição do último caractere), caso o aviso de redimensionamento não venha
        void Medir()
        {
            if (!IsHandleCreated || TextLength == 0) return;
            int y = GetPositionFromCharIndex(TextLength - 1).Y;
            int alt = y + Font.Height + Escala.D(4);
            if (alt + Escala.D(12) > AlturaConteudo) Ajustar(alt);
        }

        int larguraMedida;
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width != larguraMedida && IsHandleCreated) { larguraMedida = Width; BeginInvoke(new Action(Medir)); }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); BeginInvoke(new Action(Medir)); }

        // a rodinha do mouse sobre o trecho rola a página, não a caixa
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        const int WM_MOUSEWHEEL = 0x020A;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEWHEEL)
            {
                Control alvo = Parent;
                while (alvo != null && !(alvo is ScrollableControl sc && sc.AutoScroll)) alvo = alvo.Parent;
                if (alvo != null && alvo.IsHandleCreated) { SendMessage(alvo.Handle, WM_MOUSEWHEEL, m.WParam, m.LParam); return; }
            }
            base.WndProc(ref m);
        }

        public void Mostrar(string rotulo, string antes, string achado, string depois, Color marca)
        {
            Clear();
            if (!string.IsNullOrEmpty(rotulo))
            {
                SelectionFont = new Font(Font.FontFamily, Font.Size * 0.85f, FontStyle.Bold);
                SelectionColor = Cores.Apagado; AppendText(rotulo + "   ");
            }
            SelectionFont = Font; SelectionColor = Cores.Tinta; AppendText(antes);
            SelectionFont = new Font(Font, FontStyle.Bold); SelectionBackColor = marca; AppendText(achado);
            SelectionFont = Font; SelectionBackColor = BackColor; AppendText(depois);
            SelectAll(); SelectionIndent = Escala.D(8); SelectionRightIndent = Escala.D(8);
            Select(0, 0);
            if (IsHandleCreated) BeginInvoke(new Action(Medir));
        }
    }

    // Quadradinhos com as cores usadas no PDF grifado
    class Legenda : Control
    {
        readonly List<KeyValuePair<Color, string>> itens;
        public Legenda(IEnumerable<KeyValuePair<Color, string>> cores)
        {
            itens = cores.ToList(); DoubleBuffered = true;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = new Font("Segoe UI", 9.5f);
        }

        IEnumerable<KeyValuePair<Rectangle, int>> Posicoes(int w)
        {
            int x = 0, y = 0, q = Escala.D(14), alt = Escala.D(22);
            for (int i = 0; i < itens.Count; i++)
            {
                int tw = q + Escala.D(6) + TextRenderer.MeasureText(itens[i].Value, Font).Width + Escala.D(16);
                if (x > 0 && x + tw > w) { x = 0; y += alt; }
                yield return new KeyValuePair<Rectangle, int>(new Rectangle(x, y, tw, alt), i);
                x += tw;
            }
        }

        public int AlturaPara(int w) => itens.Count == 0 ? 0 : Posicoes(w).Max(p => p.Key.Bottom);

        protected override void OnPaint(PaintEventArgs e)
        {
            int q = Escala.D(14);
            foreach (var p in Posicoes(Width))
            {
                var r = p.Key; var it = itens[p.Value];
                using (var b = new SolidBrush(it.Key)) e.Graphics.FillRectangle(b, r.X, r.Y + (r.Height - q) / 2, q, q);
                TextRenderer.DrawText(e.Graphics, it.Value, Font, new Point(r.X + q + Escala.D(6), r.Y + (r.Height - Font.Height) / 2), Cores.Tinta);
            }
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
    }

    // Área tracejada para soltar o arquivo
    class ZonaSoltar : Panel
    {
        public bool Sobre;
        public ZonaSoltar() { DoubleBuffered = true; BackColor = Cores.Suave; Cursor = Cursors.Hand; }
        protected override void OnPaintBackground(PaintEventArgs e) => Cores.FundoDoPai(this, e.Graphics);
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(Escala.D(1), Escala.D(1), Width - Escala.D(3), Height - Escala.D(3));
            using (var caminho = Cores.Arredondado(r, Escala.D(Cores.Raio)))
            {
                using (var b = new SolidBrush(Sobre ? Cores.PressionadoBotao : BackColor)) g.FillPath(b, caminho);
                using (var p = new Pen(Sobre ? Cores.Destaque2 : Cores.BordaControle, Escala.D(Sobre ? 2 : 1)) { DashStyle = DashStyle.Dash })
                    g.DrawPath(p, caminho);
            }
            // ícone de documento
            int iw = Escala.D(44), ih = Escala.D(54), x = (Width - iw) / 2, y = Escala.D(30);
            using (var p = new Pen(Cores.Destaque, Escala.D(3)) { LineJoin = LineJoin.Round })
            {
                var c = Escala.D(14);
                g.DrawPolygon(p, new[] { new Point(x, y), new Point(x + iw - c, y), new Point(x + iw, y + c), new Point(x + iw, y + ih), new Point(x, y + ih) });
                g.DrawLines(p, new[] { new Point(x + iw - c, y), new Point(x + iw - c, y + c), new Point(x + iw, y + c) });
                for (int i = 0; i < 3; i++) g.DrawLine(p, x + Escala.D(10), y + Escala.D(24) + i * Escala.D(9), x + iw - Escala.D(10), y + Escala.D(24) + i * Escala.D(9));
            }
        }
    }

    // Botão com cantos arredondados, nas mesmas cores dos botões da outra aba
    class Botao : Button
    {
        readonly bool principal;
        bool sobre, pressionado;

        public Botao(string texto, bool principal = false)
        {
            this.principal = principal;
            Text = texto; FlatStyle = FlatStyle.Flat; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(Escala.D(12), Escala.D(6), Escala.D(12), Escala.D(6));
            Margin = new Padding(0, 0, Escala.D(8), 0);
            Cursor = Cursors.Hand; UseVisualStyleBackColor = false;
            Font = new Font("Segoe UI", 10f, principal ? FontStyle.Bold : FontStyle.Regular);
            FlatAppearance.BorderSize = 0;
            BackColor = principal ? Cores.Destaque : Cores.Papel;
            ForeColor = principal ? Color.White : Cores.Tinta;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        protected override void OnMouseEnter(EventArgs e) { sobre = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { sobre = pressionado = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressionado = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressionado = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Cores.FundoDoPai(this, g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fundo, borda, texto;
            if (!Enabled) { fundo = Cores.Hex("#f5f5f5"); borda = Cores.Hex("#e5e5e5"); texto = Cores.Hex("#a0a0a0"); }
            else if (principal)
            {
                fundo = pressionado ? Cores.Tinta : sobre ? Cores.Destaque2 : Cores.Destaque;
                borda = fundo; texto = Color.White;
            }
            else
            {
                fundo = pressionado ? Cores.PressionadoBotao : sobre ? Cores.SobreBotao : Cores.Papel;
                borda = Cores.BordaControle; texto = Cores.Tinta;
            }
            using (var caminho = Cores.Arredondado(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Escala.D(4)))
            {
                using (var b = new SolidBrush(fundo)) g.FillPath(b, caminho);
                using (var p = new Pen(borda)) g.DrawPath(p, caminho);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, texto,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues)
                using (var p = new Pen(Cores.Destaque2) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(p, Escala.D(3), Escala.D(3), Width - Escala.D(7), Height - Escala.D(7));
        }
    }
}
