using ClosedXML.Excel;
using Infrastructure.Models;
using Infrastructure.Services.Interfaces;

namespace Infrastructure.Services.Implementations
{
    /// <summary>
    /// Genera el reporte Excel "Processed Surveys" con el mismo formato que el export del admin-center:
    /// hoja General, encabezado congelado, una fila por encuesta y "Total: N" al final.
    /// Las columnas son dinámicas (las define el SP); las fotos van al final de cada fila.
    /// </summary>
    public class ExcelServices : IExcelServices
    {
        public IProcessedSurveysWorkbook CreateProcessedSurveysWorkbook(Translator translator)
            => new ProcessedSurveysWorkbook(translator);

        public byte[] BuildProcessedSurveysWorkbook(List<SurveyProcessedXlsxRow> rows, Translator translator)
        {
            using var workbook = CreateProcessedSurveysWorkbook(translator);
            workbook.AddRows(rows);
            return workbook.Finish();
        }

        private sealed class ProcessedSurveysWorkbook : IProcessedSurveysWorkbook
        {
            private const string SheetName = "General";
            private const string TotalPrefix = "Total:";
            private const int PhotoDisplayPx = 120;   // lado mayor con el que se muestra cada foto en el xlsx

            private readonly Translator _translator;
            private readonly XLWorkbook _workbook = new();
            private readonly IXLWorksheet _ws;
            private List<string>? _columns;           // visibles, en el orden del SP (se fijan con el primer lote)
            private int _photoColumns;                // máximo de fotos de una encuesta
            private int _nextRow = 2;

            public ProcessedSurveysWorkbook(Translator translator)
            {
                _translator = translator;
                _ws = _workbook.Worksheets.Add(SheetName);
            }

            public int RowCount => _nextRow - 2;

            public void AddRows(IEnumerable<SurveyProcessedXlsxRow> rows)
            {
                var batch = rows as IList<SurveyProcessedXlsxRow> ?? rows.ToList();
                if (batch.Count == 0) return;

                // Columnas visibles en el orden del SP; las que empiezan con "_" son técnicas.
                _columns ??= batch.OrderByDescending(r => r.Columns.Count).First().Columns
                                  .Select(c => c.Name)
                                  .Where(n => !n.StartsWith('_'))
                                  .ToList();
                int firstPhotoColumn = _columns.Count + 1;

                foreach (var item in batch)
                {
                    int row = _nextRow++;
                    var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (var c in item.Columns) values[c.Name] = c.Value;

                    for (int c = 0; c < _columns.Count; c++)
                    {
                        if (values.TryGetValue(_columns[c], out var value))
                            WriteValue(_ws.Cell(row, c + 1), value, _translator);
                    }

                    int maxPhotoHeight = 0;
                    for (int i = 0; i < item.Images.Count; i++)
                    {
                        var photo = item.Images[i];
                        var (w, h) = Fit(photo.Width, photo.Height, PhotoDisplayPx);
                        maxPhotoHeight = Math.Max(maxPhotoHeight, h);

                        using var stream = new MemoryStream(photo.Data);
                        _ws.AddPicture(stream, $"img_{Guid.NewGuid():N}"[..31]) // ClosedXML: máx. 31 caracteres
                           .MoveTo(_ws.Cell(row, firstPhotoColumn + i), 3, 3)
                           .WithSize(w, h);
                    }

                    if (maxPhotoHeight > 0)
                        _ws.Row(row).Height = maxPhotoHeight * 0.75 + 6; // px -> puntos, con margen

                    _photoColumns = Math.Max(_photoColumns, item.Images.Count);
                }
            }

            public byte[] Finish()
            {
                var columns = _columns ?? [];
                WriteHeader(columns);

                int lastColumn = columns.Count + _photoColumns;
                if (RowCount > 0 && lastColumn > 0)
                    _ws.Range(2, 1, _nextRow - 1, lastColumn).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                // Fila de total, igual que el export del admin-center.
                var total = _ws.Cell(_nextRow, 1);
                total.Value = $"{TotalPrefix} {RowCount}";
                total.Style.Font.Bold = true;

                using var output = new MemoryStream();
                _workbook.SaveAs(output);
                return output.ToArray();
            }

            public void Dispose() => _workbook.Dispose();

            /// <summary>Encabezados traducidos al idioma por defecto.</summary>
            private void WriteHeader(List<string> columns)
            {
                for (int c = 0; c < columns.Count; c++)
                {
                    string text = Translate(columns[c], _translator);
                    _ws.Cell(1, c + 1).Value = text;
                    _ws.Column(c + 1).Width = Math.Clamp(text.Length + 4, 12, 40);
                }

                string imagesText = _translator["lbl_images", "Images"];
                for (int i = 0; i < _photoColumns; i++)
                {
                    int col = columns.Count + 1 + i;
                    _ws.Cell(1, col).Value = _photoColumns == 1 ? imagesText : $"{imagesText} {i + 1}";
                    _ws.Column(col).Width = PhotoDisplayPx / 7.0 + 2; // ~7 px por unidad de ancho
                }

                int lastColumn = columns.Count + _photoColumns;
                if (lastColumn == 0) return;

                var header = _ws.Range(1, 1, 1, lastColumn);
                header.Style.Font.Bold = true;
                header.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E78");
                header.Style.Font.FontColor = XLColor.White;
                _ws.SheetView.FreezeRows(1);
            }

            /// <summary>Escribe el valor según su tipo de SQL (convenciones documentadas en el SP).</summary>
            private static void WriteValue(IXLCell cell, object? value, Translator t)
            {
                switch (value)
                {
                    case null or DBNull:
                        cell.Value = Blank.Value;
                        break;
                    case bool b:
                        cell.Value = b ? t["lbl_yes", "Yes"] : t["lbl_no", "No"];
                        break;
                    case DateTime d:
                        cell.Value = d;
                        cell.Style.DateFormat.Format = d.TimeOfDay == TimeSpan.Zero ? "yyyy-mm-dd" : "yyyy-mm-dd hh:mm:ss";
                        break;
                    case DateTimeOffset dto:
                        cell.Value = dto.DateTime;
                        cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
                        break;
                    case byte or short or int or long or decimal or double or float:
                        cell.Value = Convert.ToDouble(value);
                        break;
                    case string s:
                        cell.Value = Translate(s, t);
                        break;
                    default:
                        cell.Value = value.ToString();
                        break;
                }
            }

            /// <summary>"llave_tolgee|Texto por defecto" → traducción; sin "|" se deja el texto tal cual.</summary>
            private static string Translate(string text, Translator t)
            {
                int sep = text.IndexOf('|');
                if (sep <= 0) return text;
                return t[text[..sep], text[(sep + 1)..]];
            }

            private static (int W, int H) Fit(int w, int h, int max)
            {
                double scale = Math.Min(1.0, (double)max / Math.Max(1, Math.Max(w, h)));
                return (Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale)));
            }
        }
    }
}
