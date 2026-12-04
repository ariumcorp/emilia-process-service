using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Infrastructure.Models;
using Infrastructure.Services.Interfaces;

namespace Infrastructure.Services.Implementations
{
    /// <summary>
    /// Genera el reporte Excel "Processed Surveys" con el mismo formato que el export del admin-center:
    /// hoja General, encabezado congelado, una fila por encuesta y "Total: N" al final.
    /// Las columnas son dinámicas (las define el SP); las fotos van al final de cada fila.
    ///
    /// El xlsx se escribe en streaming (ZIP sin seek) sobre el stream de destino, p. ej. el de Azure Blob:
    ///   - cada foto se escribe al zip apenas llega y se libera (xl/media/imageN.jpeg);
    ///   - las filas y las anclas de las fotos van a archivos temporales en disco;
    ///   - al cerrar se arman sheet1.xml, drawing1.xml y las partes fijas.
    /// La memoria no crece con el tamaño del reporte y no hay límite de 2 GB por byte[].
    /// </summary>
    public class ExcelServices : IExcelServices
    {
        public IProcessedSurveysWorkbook CreateProcessedSurveysWorkbook(Translator translator, Stream output)
            => new ProcessedSurveysWorkbook(translator, output);

        private sealed class ProcessedSurveysWorkbook : IProcessedSurveysWorkbook
        {
            private const string TotalPrefix = "Total:";
            private const int PhotoDisplayPx = 150;   // lado mayor con el que se muestra cada foto en el xlsx
            private const int PhotoOffsetPx = 3;      // margen de la foto dentro de su celda
            private const int MinColumnWidth = 12;
            private const int MaxColumnWidth = 40;
            private const int MaxExcelRows = 1_048_576;
            private const int MaxCellText = 32_767;
            private const long EmuPerPx = 9525;

            // Estilos (índices de cellXfs en styles.xml).
            private const int StyleCell = 1;          // centrado vertical
            private const int StyleDate = 2;          // yyyy-mm-dd
            private const int StyleDateTime = 3;      // yyyy-mm-dd hh:mm:ss
            private const int StyleHeader = 4;        // negrita blanca sobre azul
            private const int StyleTotal = 5;         // negrita

            private const string NsMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            private const string NsRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            private const string NsPkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";

            private readonly Translator _translator;
            private readonly ZipArchive _zip;
            private readonly string _rowsPath = Path.GetTempFileName();
            private readonly string _anchorsPath = Path.GetTempFileName();
            private readonly XmlWriter _rows;
            private readonly XmlWriter _anchors;

            private List<string>? _columns;           // visibles, en el orden del SP (se fijan con el primer lote)
            private int[] _contentWidths = [];        // caracteres del valor más largo de cada columna
            private int _photoColumns;                // máximo de fotos de una encuesta
            private int _imageCount;
            private int _nextRow = 2;
            private bool _finished;

            public ProcessedSurveysWorkbook(Translator translator, Stream output)
            {
                _translator = translator;
                _zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8);
                _rows = CreateFragmentWriter(_rowsPath);
                _anchors = CreateFragmentWriter(_anchorsPath);
            }

            public int RowCount => _nextRow - 2;

            public int ImageCount => _imageCount;

            public void AddRows(IEnumerable<SurveyProcessedXlsxRow> rows)
            {
                if (_finished) throw new InvalidOperationException("El reporte ya se cerró.");
                var batch = rows as IList<SurveyProcessedXlsxRow> ?? rows.ToList();
                if (batch.Count == 0) return;

                // Fila 1 = encabezado, última = total.
                if (_nextRow + batch.Count > MaxExcelRows)
                    throw new InvalidOperationException(
                        $"El reporte supera el máximo de filas de Excel ({MaxExcelRows - 2} encuestas por hoja).");

                // Columnas visibles en el orden del SP; las que empiezan con "_" son técnicas.
                _columns ??= batch.OrderByDescending(r => r.Columns.Count).First().Columns
                                  .Select(c => c.Name)
                                  .Where(n => !n.StartsWith('_'))
                                  .ToList();
                if (_contentWidths.Length != _columns.Count) _contentWidths = new int[_columns.Count];
                int firstPhotoColumn = _columns.Count; // base 0

                foreach (var item in batch)
                {
                    int row = _nextRow++;
                    var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (var c in item.Columns) values[c.Name] = c.Value;

                    int maxPhotoHeight = 0;
                    for (int i = 0; i < item.Images.Count; i++)
                        maxPhotoHeight = Math.Max(maxPhotoHeight, Fit(item.Images[i].Width, item.Images[i].Height, PhotoDisplayPx).H);

                    _rows.WriteStartElement("row");
                    _rows.WriteAttributeString("r", row.ToString(CultureInfo.InvariantCulture));
                    if (maxPhotoHeight > 0)
                    {
                        _rows.WriteAttributeString("ht", (maxPhotoHeight * 0.75 + 6).ToString("0.##", CultureInfo.InvariantCulture)); // px -> puntos
                        _rows.WriteAttributeString("customHeight", "1");
                    }

                    for (int c = 0; c < _columns.Count; c++)
                    {
                        if (values.TryGetValue(_columns[c], out var value))
                            _contentWidths[c] = Math.Max(_contentWidths[c], WriteValue(_rows, CellRef(c, row), value, _translator));
                    }
                    _rows.WriteEndElement();

                    for (int i = 0; i < item.Images.Count; i++)
                        AddPicture(item.Images[i], firstPhotoColumn + i, row - 1);

                    _photoColumns = Math.Max(_photoColumns, item.Images.Count);
                }
            }

            public void Finish()
            {
                if (_finished) return;
                _finished = true;

                _rows.Flush();
                _anchors.Flush();
                _rows.Dispose();
                _anchors.Dispose();

                var columns = _columns ?? [];
                bool hasImages = _imageCount > 0;

                WriteSheet(columns, hasImages);
                if (hasImages)
                {
                    WriteDrawing();
                    WriteDrawingRels();
                }

                WriteEntry("[Content_Types].xml", ContentTypes(hasImages));
                WriteEntry("_rels/.rels",
                    $"""<Relationships xmlns="{NsPkgRel}"><Relationship Id="rId1" Type="{NsRel}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
                WriteEntry("xl/workbook.xml",
                    $"""<workbook xmlns="{NsMain}" xmlns:r="{NsRel}"><sheets><sheet name="General" sheetId="1" r:id="rId1"/></sheets></workbook>""");
                WriteEntry("xl/_rels/workbook.xml.rels",
                    $"""<Relationships xmlns="{NsPkgRel}"><Relationship Id="rId1" Type="{NsRel}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{NsRel}/styles" Target="styles.xml"/></Relationships>""");
                WriteEntry("xl/styles.xml", Styles);
                if (hasImages)
                    WriteEntry("xl/worksheets/_rels/sheet1.xml.rels",
                        $"""<Relationships xmlns="{NsPkgRel}"><Relationship Id="rId1" Type="{NsRel}/drawing" Target="../drawings/drawing1.xml"/></Relationships>""");

                // Escribe el directorio central del zip en el stream de destino.
                _zip.Dispose();
            }

            public void Dispose()
            {
                if (!_finished)
                {
                    _rows.Dispose();
                    _anchors.Dispose();
                    _zip.Dispose();
                    _finished = true;
                }
                TryDelete(_rowsPath);
                TryDelete(_anchorsPath);
            }

            /// <summary>La foto va directo al zip; en el drawing solo queda su ancla.</summary>
            private void AddPicture(ImageThumbnail photo, int col, int row0)
            {
                int n = ++_imageCount;
                var entry = _zip.CreateEntry($"xl/media/image{n}.jpeg", CompressionLevel.NoCompression); // JPEG ya viene comprimido
                using (var s = entry.Open())
                    s.Write(photo.Data, 0, photo.Data.Length);

                var (w, h) = Fit(photo.Width, photo.Height, PhotoDisplayPx);
                string cx = (w * EmuPerPx).ToString(CultureInfo.InvariantCulture);
                string cy = (h * EmuPerPx).ToString(CultureInfo.InvariantCulture);
                string off = (PhotoOffsetPx * EmuPerPx).ToString(CultureInfo.InvariantCulture);

                _anchors.WriteRaw(
                    $"""<xdr:oneCellAnchor><xdr:from><xdr:col>{col}</xdr:col><xdr:colOff>{off}</xdr:colOff><xdr:row>{row0}</xdr:row><xdr:rowOff>{off}</xdr:rowOff></xdr:from><xdr:ext cx="{cx}" cy="{cy}"/><xdr:pic><xdr:nvPicPr><xdr:cNvPr id="{n + 1}" name="Picture {n}"/><xdr:cNvPicPr><a:picLocks noChangeAspect="1"/></xdr:cNvPicPr></xdr:nvPicPr><xdr:blipFill><a:blip r:embed="rId{n}"/><a:stretch><a:fillRect/></a:stretch></xdr:blipFill><xdr:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="{cx}" cy="{cy}"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></xdr:spPr></xdr:pic><xdr:clientData/></xdr:oneCellAnchor>""");
            }

            private void WriteSheet(List<string> columns, bool hasImages)
            {
                int lastColumn = columns.Count + _photoColumns;
                var entry = _zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Fastest);
                using var s = entry.Open();
                using (var w = new StreamWriter(s, new UTF8Encoding(false), 64 * 1024, leaveOpen: true))
                {
                    w.Write($"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{NsMain}" xmlns:r="{NsRel}">""");
                    w.Write("""<sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");

                    // Encabezados traducidos y anchos: cubren el encabezado y el valor más largo
                    // (si una fecha no cabe, Excel muestra "#####").
                    var headers = new List<string>(lastColumn);
                    if (lastColumn > 0) w.Write("<cols>");
                    for (int c = 0; c < columns.Count; c++)
                    {
                        string text = Translate(columns[c], _translator);
                        headers.Add(text);
                        int content = c < _contentWidths.Length ? _contentWidths[c] : 0;
                        int width = Math.Clamp(Math.Max(text.Length + 4, content + 2), MinColumnWidth, MaxColumnWidth);
                        w.Write($"""<col min="{c + 1}" max="{c + 1}" width="{width}" customWidth="1"/>""");
                    }
                    string imagesText = _translator["lbl_images", "Images"];
                    for (int i = 0; i < _photoColumns; i++)
                    {
                        int col = columns.Count + 1 + i;
                        headers.Add(_photoColumns == 1 ? imagesText : $"{imagesText} {i + 1}");
                        double width = PhotoDisplayPx / 7.0 + 2; // ~7 px por unidad de ancho
                        w.Write($"""<col min="{col}" max="{col}" width="{width.ToString("0.##", CultureInfo.InvariantCulture)}" customWidth="1"/>""");
                    }
                    if (lastColumn > 0) w.Write("</cols>");

                    w.Write("<sheetData>");
                    w.Write("""<row r="1">""");
                    for (int c = 0; c < headers.Count; c++)
                        w.Write($"""<c r="{CellRef(c, 1)}" s="{StyleHeader}" t="inlineStr"><is><t>{Escape(headers[c])}</t></is></c>""");
                    w.Write("</row>");
                    w.Flush();
                }

                // Filas de datos (ya escritas en disco).
                using (var rows = File.OpenRead(_rowsPath))
                    rows.CopyTo(s);

                using (var w = new StreamWriter(s, new UTF8Encoding(false), 4 * 1024, leaveOpen: true))
                {
                    // Fila de total, igual que el export del admin-center.
                    w.Write($"""<row r="{_nextRow}"><c r="{CellRef(0, _nextRow)}" s="{StyleTotal}" t="inlineStr"><is><t>{TotalPrefix} {RowCount}</t></is></c></row>""");
                    w.Write("</sheetData>");
                    if (hasImages) w.Write("""<drawing r:id="rId1"/>""");
                    w.Write("</worksheet>");
                }
            }

            private void WriteDrawing()
            {
                var entry = _zip.CreateEntry("xl/drawings/drawing1.xml", CompressionLevel.Fastest);
                using var s = entry.Open();
                using (var w = new StreamWriter(s, new UTF8Encoding(false), 4 * 1024, leaveOpen: true))
                    w.Write($"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><xdr:wsDr xmlns:xdr="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="{NsRel}">""");

                using (var anchors = File.OpenRead(_anchorsPath))
                    anchors.CopyTo(s);

                using (var w = new StreamWriter(s, new UTF8Encoding(false), 1024, leaveOpen: true))
                    w.Write("</xdr:wsDr>");
            }

            private void WriteDrawingRels()
            {
                var entry = _zip.CreateEntry("xl/drawings/_rels/drawing1.xml.rels", CompressionLevel.Fastest);
                using var s = entry.Open();
                using var w = new StreamWriter(s, new UTF8Encoding(false), 64 * 1024);
                w.Write($"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{NsPkgRel}">""");
                for (int n = 1; n <= _imageCount; n++)
                    w.Write($"""<Relationship Id="rId{n}" Type="{NsRel}/image" Target="../media/image{n}.jpeg"/>""");
                w.Write("</Relationships>");
            }

            private void WriteEntry(string name, string xml)
            {
                var entry = _zip.CreateEntry(name, CompressionLevel.Fastest);
                using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                if (!xml.StartsWith("<?xml")) w.Write("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
                w.Write(xml);
            }

            private static string ContentTypes(bool hasImages) =>
                """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">"""
                + """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>"""
                + """<Default Extension="xml" ContentType="application/xml"/>"""
                + (hasImages ? """<Default Extension="jpeg" ContentType="image/jpeg"/>""" : "")
                + """<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>"""
                + """<Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>"""
                + """<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>"""
                + (hasImages ? """<Override PartName="/xl/drawings/drawing1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawing+xml"/>""" : "")
                + "</Types>";

            /// <summary>cellXfs: 0 default, 1 celda, 2 fecha, 3 fecha-hora, 4 encabezado, 5 total.</summary>
            private const string Styles =
                """<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">"""
                + """<numFmts count="2"><numFmt numFmtId="164" formatCode="yyyy-mm-dd"/><numFmt numFmtId="165" formatCode="yyyy-mm-dd hh:mm:ss"/></numFmts>"""
                + """<fonts count="3"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts>"""
                + """<fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF1F4E78"/><bgColor indexed="64"/></patternFill></fill></fills>"""
                + """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>"""
                + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
                + """<cellXfs count="6">"""
                + """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>"""
                + """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment vertical="center"/></xf>"""
                + """<xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyAlignment="1"><alignment vertical="center"/></xf>"""
                + """<xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyAlignment="1"><alignment vertical="center"/></xf>"""
                + """<xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/>"""
                + """<xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"/>"""
                + "</cellXfs>"
                + """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>"""
                + "</styleSheet>";

            /// <summary>
            /// Escribe el valor según su tipo de SQL (convenciones documentadas en el SP).
            /// Devuelve cuántos caracteres ocupa al mostrarse, para calcular el ancho de la columna.
            /// </summary>
            private static int WriteValue(XmlWriter w, string cellRef, object? value, Translator t)
            {
                switch (value)
                {
                    case null or DBNull:
                        return 0;
                    case bool b:
                        return WriteText(w, cellRef, b ? t["lbl_yes", "Yes"] : t["lbl_no", "No"]);
                    case DateTime d:
                        bool dateOnly = d.TimeOfDay == TimeSpan.Zero;
                        WriteNumber(w, cellRef, d.ToOADate(), dateOnly ? StyleDate : StyleDateTime);
                        return dateOnly ? "yyyy-mm-dd".Length : "yyyy-mm-dd hh:mm:ss".Length;
                    case DateTimeOffset dto:
                        WriteNumber(w, cellRef, dto.DateTime.ToOADate(), StyleDateTime);
                        return "yyyy-mm-dd hh:mm:ss".Length;
                    case byte or short or int or long or decimal or double or float:
                        var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                        if (double.IsNaN(number) || double.IsInfinity(number)) return 0;
                        WriteNumber(w, cellRef, number, StyleCell);
                        return number.ToString(CultureInfo.InvariantCulture).Length;
                    case string s:
                        return WriteText(w, cellRef, Translate(s, t));
                    default:
                        return WriteText(w, cellRef, value.ToString() ?? string.Empty);
                }
            }

            private static void WriteNumber(XmlWriter w, string cellRef, double value, int style)
            {
                w.WriteStartElement("c");
                w.WriteAttributeString("r", cellRef);
                w.WriteAttributeString("s", style.ToString(CultureInfo.InvariantCulture));
                w.WriteElementString("v", value.ToString("R", CultureInfo.InvariantCulture));
                w.WriteEndElement();
            }

            private static int WriteText(XmlWriter w, string cellRef, string text)
            {
                text = CleanText(text);
                w.WriteStartElement("c");
                w.WriteAttributeString("r", cellRef);
                w.WriteAttributeString("s", StyleCell.ToString(CultureInfo.InvariantCulture));
                w.WriteAttributeString("t", "inlineStr");
                w.WriteStartElement("is");
                w.WriteStartElement("t");
                if (text.Length > 0 && (char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[^1])))
                    w.WriteAttributeString("xml", "space", null, "preserve");
                w.WriteString(text);
                w.WriteEndElement();
                w.WriteEndElement();
                w.WriteEndElement();
                return text.Length;
            }

            /// <summary>Quita caracteres que XML no admite y recorta al máximo de una celda de Excel.</summary>
            private static string CleanText(string text)
            {
                if (text.Length > MaxCellText) text = text[..MaxCellText];
                bool valid = true;
                foreach (char ch in text)
                    if (!XmlConvert.IsXmlChar(ch) && !char.IsSurrogate(ch)) { valid = false; break; }
                if (valid) return text;

                var sb = new StringBuilder(text.Length);
                foreach (char ch in text)
                    if (XmlConvert.IsXmlChar(ch) || char.IsSurrogate(ch)) sb.Append(ch);
                return sb.ToString();
            }

            private static string Escape(string text)
            {
                var sb = new StringBuilder();
                foreach (char ch in CleanText(text))
                {
                    sb.Append(ch switch
                    {
                        '&' => "&amp;",
                        '<' => "&lt;",
                        '>' => "&gt;",
                        '"' => "&quot;",
                        _ => ch.ToString(),
                    });
                }
                return sb.ToString();
            }

            /// <summary>"llave_tolgee|Texto por defecto" → traducción; sin "|" se deja el texto tal cual.</summary>
            private static string Translate(string text, Translator t)
            {
                int sep = text.IndexOf('|');
                if (sep <= 0) return text;
                return t[text[..sep], text[(sep + 1)..]];
            }

            /// <summary>Referencia de celda: columna base 0, fila base 1 (0,2 → "A2").</summary>
            private static string CellRef(int col, int row)
            {
                var letters = new StringBuilder();
                for (int n = col + 1; n > 0; n = (n - 1) / 26)
                    letters.Insert(0, (char)('A' + (n - 1) % 26));
                return letters.Append(row.ToString(CultureInfo.InvariantCulture)).ToString();
            }

            private static (int W, int H) Fit(int w, int h, int max)
            {
                double scale = Math.Min(1.0, (double)max / Math.Max(1, Math.Max(w, h)));
                return (Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale)));
            }

            private static XmlWriter CreateFragmentWriter(string path) =>
                XmlWriter.Create(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024),
                    new XmlWriterSettings
                    {
                        ConformanceLevel = ConformanceLevel.Fragment,
                        Encoding = new UTF8Encoding(false),
                        OmitXmlDeclaration = true,
                        CloseOutput = true,
                        CheckCharacters = false, // el texto ya pasó por CleanText
                    });

            private static void TryDelete(string path)
            {
                try { File.Delete(path); } catch { /* temporal: si no se puede borrar, lo limpia el sistema */ }
            }
        }
    }
}
