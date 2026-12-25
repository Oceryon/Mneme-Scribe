using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Tiron.Reunions;

/// <summary>Les formats de sortie d'une transcription.</summary>
public static class Exports
{
    public static void Ecrire(Reunion r, string chemin)
    {
        if (Path.GetExtension(chemin).Equals(".docx", StringComparison.OrdinalIgnoreCase)) { Docx(r, chemin); return; }
        if (Paquet.EnEstUn(chemin)) { Paquet.Ecrire(r, chemin); return; }
        var texte = Path.GetExtension(chemin).ToLowerInvariant() switch { ".md" => Markdown(r), ".srt" => Srt(r), ".vtt" => Vtt(r), _ => Texte(r) };
        File.WriteAllText(chemin, texte, new UTF8Encoding(true));
    }

    /// <summary>Les tours de parole, et si un moment y a été marqué.</summary>
    static IEnumerable<(string Nom, double Debut, string Texte, string Marque)> Tours(Reunion r)
    {
        var tours = r.Tours().ToList();
        var marques = r.Marques([.. tours.Select(t => t.Debut)]);
        return tours.Select((t, i) => (t.Nom, t.Debut, t.Texte, marques.Contains(i) ? "★ " : ""));
    }

    /// <summary>La consigne d'origine ; chacun peut la remplacer par la sienne.</summary>
    public const string Consigne = """
        Voici la transcription automatique d'une réunion. Rédiges-en le compte rendu, en français :
        1. l'essentiel, en trois phrases au plus ;
        2. les décisions prises ;
        3. les actions à mener : qui, quoi, pour quand ;
        4. les points restés ouverts.
        N'écris que ce qui a été dit. La transcription contient des erreurs, surtout sur les noms et les chiffres : signale ce qui te paraît douteux au lieu de le deviner. Une rubrique sans matière se dit vide. Les invités ne sont pas forcément venus. Les notes, s'il y en a, ont été prises à la main : en cas de doute, elles l'emportent sur la transcription. Une étoile (★) marque un moment jugé important pendant la réunion.

        """;

    /// <summary>Le texte précédé d'une consigne, à coller dans l'assistant de son choix.</summary>
    public static string PourCompteRendu(Reunion r, string? consigne = null) => (string.IsNullOrWhiteSpace(consigne) ? Consigne : consigne).Trim().ReplaceLineEndings("\r\n") + "\r\n\r\n" + Texte(r);

    static string SousTitre(Reunion r) =>
        $"{r.Date.ToString("dddd d MMMM yyyy 'à' HH'h'mm", CultureInfo.GetCultureInfo("fr-FR"))}, {Reunion.Heure(r.Duree)}";

    /// <summary>Ce que l'agenda a apporté : « Invités » et non « Présents », personne n'a fait l'appel.</summary>
    static IEnumerable<(string Quoi, string Texte)> Contexte(Reunion r)
    {
        if (r.Lieu.Length > 0) yield return ("Lieu", r.Lieu);
        if (r.Invites.Count > 0) yield return ("Invités", string.Join(", ", r.Invites));
        if (r.OrdreDuJour.Length > 0) yield return ("Ordre du jour", r.OrdreDuJour);
        if (r.Notes.Trim().Length > 0) yield return ("Notes", r.Notes.Trim());
    }

    public static string Texte(Reunion r)
    {
        var s = new StringBuilder().AppendLine(r.Titre).AppendLine(SousTitre(r));
        foreach (var (quoi, t) in Contexte(r)) s.AppendLine($"{quoi} : {(t.Contains('\n') ? "\r\n" + t.ReplaceLineEndings("\r\n") : t)}");
        s.AppendLine();
        foreach (var (nom, debut, texte, marque) in Tours(r)) s.AppendLine($"{marque}[{Reunion.Heure(debut)}] {nom} : {texte}").AppendLine();
        return s.ToString();
    }

    public static string Markdown(Reunion r)
    {
        var s = new StringBuilder().AppendLine($"# {Echapper(r.Titre)}").AppendLine().AppendLine(SousTitre(r)).AppendLine();
        foreach (var (quoi, t) in Contexte(r)) s.AppendLine($"**{quoi}** : {(t.Contains('\n') ? "\r\n\r\n" : "")}{Echapper(t).ReplaceLineEndings("  \r\n")}").AppendLine();
        foreach (var (nom, debut, texte, marque) in Tours(r)) s.AppendLine($"{marque}**{Echapper(nom)}** ({Reunion.Heure(debut)}) : {Echapper(texte)}").AppendLine();
        return s.ToString();
    }

    static string Echapper(string t)
    {
        var s = new StringBuilder(t.Length);
        foreach (var c in t) { if (c is '\\' or '*' or '_' or '`' or '[' or ']' or '<' or '#') s.Append('\\'); s.Append(c); }
        return s.ToString();
    }

    public static string Srt(Reunion r)
    {
        var s = new StringBuilder(); var n = 0;
        foreach (var (debut, fin, texte) in SousTitres(r)) s.Append(++n).Append("\r\n").Append($"{Instant(debut, ',')} --> {Instant(fin, ',')}\r\n{texte}\r\n\r\n");
        return s.ToString();
    }

    public static string Vtt(Reunion r)
    {
        var s = new StringBuilder("WEBVTT\n\n");
        foreach (var (debut, fin, texte) in SousTitres(r)) s.Append($"{Instant(debut, '.')} --> {Instant(fin, '.')}\n{texte.Replace("&", "&amp;").Replace("<", "&lt;").Replace("-->", "→")}\n\n");
        return s.ToString();
    }

    static string Instant(double t, char virgule)
    {
        var d = TimeSpan.FromMilliseconds(Math.Round(Math.Max(0, t) * 1000));
        return $"{(int)d.TotalHours:00}:{d.Minutes:00}:{d.Seconds:00}{virgule}{d.Milliseconds:000}";
    }

    /// <summary>
    /// Sous-titres de deux lignes au plus. Le temps d'une réplique est partagé au prorata des lettres :
    /// elle dure au plus une vingtaine de secondes, l'écart reste donc petit, même après une correction du texte.
    /// </summary>
    static IEnumerable<(double, double, string)> SousTitres(Reunion r)
    {
        const int Maximum = 84;
        foreach (var p in r.Repliques)
        {
            var morceaux = new List<string>(); var ligne = "";
            foreach (var mot in p.Texte.Split((char[])[' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (ligne.Length > 0 && ligne.Length + 1 + mot.Length > Maximum) { morceaux.Add(ligne); ligne = mot; }
                else ligne = ligne.Length == 0 ? mot : ligne + " " + mot;
            }
            if (ligne.Length > 0) morceaux.Add(ligne);
            double total = morceaux.Sum(m => m.Length), passe = 0, duree = Math.Max(p.Fin - p.Debut, 0.5);
            foreach (var m in morceaux)
            {
                var debut = p.Debut + duree * passe / total; passe += m.Length;
                yield return (debut, p.Debut + duree * passe / total, EnDeuxLignes(m));
            }
        }
    }

    static string EnDeuxLignes(string m)
    {
        if (m.Length <= 42) return m;
        var milieu = Enumerable.Range(0, m.Length).Where(i => m[i] == ' ').OrderBy(i => Math.Abs(i - m.Length / 2)).FirstOrDefault(-1);
        return milieu < 0 ? m : m[..milieu] + "\r\n" + m[(milieu + 1)..];
    }

    static void Docx(Reunion r, string chemin)
    {
        const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        using var flux = File.Create(chemin);
        using var zip = new ZipArchive(flux, ZipArchiveMode.Create);
        void Piece(string nom, string contenu) { using var s = new StreamWriter(zip.CreateEntry(nom).Open(), new UTF8Encoding(false)); s.Write(contenu); }
        Piece("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/><Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/></Types>""");
        Piece("_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
        Piece("word/_rels/document.xml.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
        Piece("word/styles.xml", $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:styles xmlns:w="{W}"><w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii="Calibri" w:hAnsi="Calibri" w:cs="Calibri"/><w:sz w:val="22"/><w:lang w:val="fr-FR"/></w:rPr></w:rPrDefault><w:pPrDefault><w:pPr><w:spacing w:after="160" w:line="264" w:lineRule="auto"/></w:pPr></w:pPrDefault></w:docDefaults><w:style w:type="paragraph" w:default="1" w:styleId="Normal"><w:name w:val="Normal"/></w:style><w:style w:type="paragraph" w:styleId="Titre1"><w:name w:val="heading 1"/><w:basedOn w:val="Normal"/><w:qFormat/><w:pPr><w:outlineLvl w:val="0"/><w:spacing w:after="60"/></w:pPr><w:rPr><w:b/><w:sz w:val="36"/></w:rPr></w:style></w:styles>""");
        using var x = XmlWriter.Create(zip.CreateEntry("word/document.xml").Open(), new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = true });
        void Bout(string texte, bool gras = false, string? couleur = null)
        {
            x.WriteStartElement("r", W);
            if (gras || couleur is not null)
            {
                x.WriteStartElement("rPr", W);
                if (gras) x.WriteElementString("b", W, null);
                if (couleur is not null) { x.WriteStartElement("color", W); x.WriteAttributeString("val", W, couleur); x.WriteEndElement(); }
                x.WriteEndElement();
            }
            x.WriteStartElement("t", W); x.WriteAttributeString("xml", "space", null, "preserve");
            // Un caractère de contrôle collé dans une correction rendrait le document illisible pour Word.
            x.WriteString(new string([.. texte.Where(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c))])); x.WriteEndElement(); x.WriteEndElement();
        }
        void Retour() { x.WriteStartElement("r", W); x.WriteElementString("br", W, null); x.WriteEndElement(); }
        x.WriteStartDocument(true);
        x.WriteStartElement("w", "document", W); x.WriteStartElement("body", W);
        x.WriteStartElement("p", W); x.WriteStartElement("pPr", W); x.WriteStartElement("pStyle", W); x.WriteAttributeString("val", W, "Titre1"); x.WriteEndElement(); x.WriteEndElement(); Bout(r.Titre); x.WriteEndElement();
        x.WriteStartElement("p", W); Bout(SousTitre(r), couleur: "666666"); x.WriteEndElement();
        foreach (var (quoi, t) in Contexte(r))
        {
            x.WriteStartElement("p", W); Bout(quoi + " : ", gras: true);
            var lignes = t.Split('\n');
            for (var i = 0; i < lignes.Length; i++)
            {
                if (i > 0 || lignes.Length > 1) Retour();
                Bout(lignes[i]);
            }
            x.WriteEndElement();
        }
        foreach (var (nom, debut, texte, marque) in Tours(r))
        {
            x.WriteStartElement("p", W);
            if (marque.Length > 0) Bout(marque, couleur: "C07F00");
            Bout(nom, gras: true); Bout($"  {Reunion.Heure(debut)}", couleur: "888888");
            Retour();
            Bout(texte); x.WriteEndElement();
        }
        x.WriteEndElement(); x.WriteEndElement(); x.WriteEndDocument();
    }
}
