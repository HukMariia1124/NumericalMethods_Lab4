using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Input;
using Lab4.Models;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;
using OxyPlot.Annotations;
using OxyPlot.Legends;

namespace Lab4.ViewModels
{
    public class RelayCommand : ICommand
    {
        private readonly Action<object?> _execute;
        private readonly Func<object?, bool>? _canExecute;
        public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
        { _execute = execute; _canExecute = canExecute; }
        public bool CanExecute(object? p) => _canExecute == null || _canExecute(p);
        public void Execute(object? p) => _execute(p);
        public event EventHandler? CanExecuteChanged
        { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
    }

    public class MainViewModel : INotifyPropertyChanged
    {
        public ObservableCollection<PointEntry> Points { get; } = new ObservableCollection<PointEntry>();

        private SplineType _splineType = SplineType.Natural;
        public SplineType SplineType
        {
            get => _splineType;
            set { _splineType = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsClampedSelected)); OnPropertyChanged(nameof(IsNaturalSelected)); }
        }
        public bool IsClampedSelected
        {
            get => SplineType == SplineType.Clamped;
            set { if (value) SplineType = SplineType.Clamped; }
        }
        public bool IsNaturalSelected
        {
            get => SplineType == SplineType.Natural;
            set { if (value) SplineType = SplineType.Natural; }
        }

        private string _dy0 = "0.1";
        public string Dy0 { get => _dy0; set { _dy0 = value; OnPropertyChanged(); } }

        private string _dyn = "-0.5";
        public string Dyn { get => _dyn; set { _dyn = value; OnPropertyChanged(); } }

        private string _step = "0.2";
        public string Step { get => _step; set { _step = value; OnPropertyChanged(); } }

        private PlotModel? _mainPlot;
        public PlotModel? MainPlot { get => _mainPlot; set { _mainPlot = value; OnPropertyChanged(); } }

        private PlotModel? _diffPlot;
        public PlotModel? DiffPlot { get => _diffPlot; set { _diffPlot = value; OnPropertyChanged(); } }

        private string _resultText = "";
        public string ResultText { get => _resultText; set { _resultText = value; OnPropertyChanged(); } }

        private bool _hasResult;
        public bool HasResult { get => _hasResult; set { _hasResult = value; OnPropertyChanged(); } }

        private string _errorText = "";
        public string ErrorText { get => _errorText; set { _errorText = value; OnPropertyChanged(); } }

        private bool _hasError;
        public bool HasError { get => _hasError; set { _hasError = value; OnPropertyChanged(); } }

        private string _maxErrorText = "";
        public string MaxErrorText { get => _maxErrorText; set { _maxErrorText = value; OnPropertyChanged(); } }

        private bool _hasMaxError;
        public bool HasMaxError { get => _hasMaxError; set { _hasMaxError = value; OnPropertyChanged(); } }

        public ICommand AddPointCommand { get; }
        public ICommand RemoveLastPointCommand { get; }
        public ICommand CalculateCommand { get; }
        public ICommand LoadFromFileCommand { get; }
        public ICommand ResetMainZoomCommand { get; }
        public ICommand ResetDiffZoomCommand { get; }

        public MainViewModel()
        {
            AddPointCommand = new RelayCommand(_ => Points.Add(new PointEntry()));
            RemoveLastPointCommand = new RelayCommand(
                _ => Points.RemoveAt(Points.Count - 1),
                _ => Points.Count > 0);
            CalculateCommand = new RelayCommand(_ => Calculate());
            LoadFromFileCommand = new RelayCommand(_ => LoadFromFile());

            ResetMainZoomCommand = new RelayCommand(_ =>
            {
                if (MainPlot != null)
                {
                    MainPlot.ResetAllAxes();
                    MainPlot.InvalidatePlot(false);
                }
            });
            ResetDiffZoomCommand = new RelayCommand(_ =>
            {
                if (DiffPlot != null)
                {
                    DiffPlot.ResetAllAxes();
                    DiffPlot.InvalidatePlot(false);
                }
            });
        }

        private void LoadFromFile()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Відкрити файл з точками",
                Filter = "Текстові файли (*.txt)|*.txt"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                var lines = System.IO.File.ReadAllLines(dlg.FileName);
                var newPoints = new List<PointEntry>();

                foreach (var rawLine in lines)
                {
                    var line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith("#") || line.StartsWith("//"))
                        continue;

                    var parts = line.Split([',', ';', '\t', ' '], StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2) continue;

                    if (double.TryParse(parts[0].Replace(',', '.'),
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out double px) &&
                        double.TryParse(parts[1].Replace(',', '.'),
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out double py))
                    {
                        newPoints.Add(new PointEntry
                        {
                            X = px.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            Y = py.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        });
                    }
                }

                if (newPoints.Count < 3)
                    throw new Exception("У файлі знайдено менше 3 коректних точок.");

                Points.Clear();
                foreach (var p in newPoints) Points.Add(p);

                HasError = false;
                ErrorText = "";
            }
            catch (Exception ex)
            {
                ErrorText = "Помилка читання файлу: " + ex.Message;
                HasError = true;
            }
        }

        private void Calculate()
        {
            HasError = false;
            ErrorText = "";
            HasResult = false;
            HasMaxError = false;
            MaxErrorText = "";

            try
            {
                if (Points.Count < 3)
                    throw new Exception("Потрібно щонайменше 3 вузлові точки.");

                double[] xs = new double[Points.Count];
                double[] ys = new double[Points.Count];
                for (int i = 0; i < Points.Count; i++)
                {
                    if (!double.TryParse(Points[i].X.Replace(',', '.'),
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out xs[i]))
                        throw new Exception($"Рядок {i + 1}: невірне значення X = '{Points[i].X}'");
                    if (!double.TryParse(Points[i].Y.Replace(',', '.'),
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out ys[i]))
                        throw new Exception($"Рядок {i + 1}: невірне значення Y = '{Points[i].Y}'");
                }

                var sorted = xs.Zip(ys, (x, y) => (x, y)).OrderBy(p => p.x).ToArray();
                xs = sorted.Select(p => p.x).ToArray();
                ys = sorted.Select(p => p.y).ToArray();

                for (int i = 1; i < xs.Length; i++)
                    if (Math.Abs(xs[i] - xs[i - 1]) < 1e-12)
                        throw new Exception($"Дублікат X = {xs[i]}");

                if (!double.TryParse(Step.Replace(',', '.'),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double step) || step <= 0)
                    throw new Exception("Невірний крок h.");

                double dy0 = 0, dyn = 0;
                if (SplineType == SplineType.Clamped)
                {
                    if (!double.TryParse(Dy0.Replace(',', '.'),
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out dy0))
                        throw new Exception("Невірне значення S'(x0).");
                    if (!double.TryParse(Dyn.Replace(',', '.'),
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out dyn))
                        throw new Exception("Невірне значення S'(xn).");
                }

                var (s0, s1, s2, s3) = InterpolationEngine.BuildCubicSpline(xs, ys, SplineType, dy0, dyn);
                var (xd, yL, yS) = InterpolationEngine.GenerateCurves(xs, ys, s0, s1, s2, s3, step);

                double xMin = xs[0], xMax = xs[^1];
                if (Math.Abs(xd[0] - xMin) > 1e-12)
                {
                    xd = new[] { xMin }.Concat(xd).ToArray();
                    yL = new[] { InterpolationEngine.Lagrange(xs, ys, xMin) }.Concat(yL).ToArray();
                    yS = new[] { InterpolationEngine.EvalSpline(xs, s0, s1, s2, s3, xMin) }.Concat(yS).ToArray();
                }
                if (Math.Abs(xd[^1] - xMax) > 1e-12)
                {
                    xd = xd.Concat([xMax]).ToArray();
                    yL = yL.Concat([InterpolationEngine.Lagrange(xs, ys, xMax)]).ToArray();
                    yS = yS.Concat([InterpolationEngine.EvalSpline(xs, s0, s1, s2, s3, xMax)]).ToArray();
                }

                var (xNon, diff) = InterpolationEngine.DifferenceAtNonNodes(xs, ys, s0, s1, s2, s3, step);

                // Максимальна абсолютна похибка обчислена тільки на невузлових точках
                double maxAbsDiff = 0;
                double maxAtX = double.NaN;
                for (int i = 0; i < diff.Length; i++)
                {
                    if (Math.Abs(diff[i]) > maxAbsDiff)
                    {
                        maxAbsDiff = Math.Abs(diff[i]);
                        maxAtX = xNon[i];
                    }
                }
                MaxErrorText = $"max |L−S| = {maxAbsDiff:G6}  при x ≈ {maxAtX:G4}";
                HasMaxError = true;

                // Якір криву різниці на обох кінцях (для графіка, ПІСЛЯ обчислення максимуму)
                {
                    double xL = xs[0], xR = xs[^1];
                    double dL = InterpolationEngine.Lagrange(xs, ys, xL) - InterpolationEngine.EvalSpline(xs, s0, s1, s2, s3, xL);
                    double dR = InterpolationEngine.Lagrange(xs, ys, xR) - InterpolationEngine.EvalSpline(xs, s0, s1, s2, s3, xR);
                    xNon = new[] { xL }.Concat(xNon).Concat([xR]).ToArray();
                    diff = new[] { dL }.Concat(diff).Concat([dR]).ToArray();
                }

                // Побудова тексту результату
                var sb = new StringBuilder();
                sb.AppendLine("==============================================");
                sb.AppendLine("  КОЕФІЦІЄНТИ КУБІЧНОГО СПЛАЙНУ");
                sb.AppendLine("==============================================");
                sb.AppendLine($"  Тип: {(SplineType == SplineType.Clamped ? "Зімкнений" : "Природній")}");
                sb.AppendLine();
                for (int k = 0; k < s0.Length; k++)
                {
                    sb.AppendLine($"  Інтервал [{xs[k]:G4}, {xs[k + 1]:G4}]:");
                    sb.AppendLine($"    S{k}(x) = {s3[k]:G6}*w^3 + {s2[k]:G6}*w^2 + {s1[k]:G6}*w + {s0[k]:G6}");
                    sb.AppendLine($"           де w = x - {xs[k]:G4}");
                }
                sb.AppendLine();

                sb.AppendLine("==============================================");
                sb.AppendLine("  ПОХИБКА АПРОКСИМАЦІЇ");
                sb.AppendLine("==============================================");
                sb.AppendLine($"  max |Лагранж - Сплайн| = {maxAbsDiff:G6}");
                sb.AppendLine($"  досягається при x ≈ {maxAtX:G4}");
                sb.AppendLine();

                sb.AppendLine("==============================================");
                sb.AppendLine("  ПОРІВНЯЛЬНА ТАБЛИЦЯ У НЕВУЗЛОВИХ ТОЧКАХ");
                sb.AppendLine("==============================================");
                sb.AppendLine($"  {"x",-10} {"Лагранж",-14} {"Сплайн",-14} {"L-S",-14}");
                sb.AppendLine($"  {new string('-', 68)}");
                for (int i = 0; i < xNon.Length; i++)
                {
                    double yLv = InterpolationEngine.Lagrange(xs, ys, xNon[i]);
                    double ySv = InterpolationEngine.EvalSpline(xs, s0, s1, s2, s3, xNon[i]);
                    double absDiff = diff[i];
                    sb.AppendLine($"  {xNon[i],-10:G4} {yLv,-14:G6} {ySv,-14:G6} {absDiff,-14:G6}");
                }
                ResultText = sb.ToString();

                // Графік 1: основні криві
                var mainModel = CreatePlotModel("Поліном Лагранжа та кубічний сплайн", "x", "y");
                var ls = new LineSeries { Title = "Поліном Лагранжа", Color = OxyColor.FromRgb(0xff, 0xd0, 0x00), StrokeThickness = 2 };
                for (int i = 0; i < xd.Length; i++) ls.Points.Add(new DataPoint(xd[i], yL[i]));
                var ss = new LineSeries { Title = "Кубічний сплайн", Color = OxyColor.FromRgb(0xff, 0x40, 0x40), StrokeThickness = 2 };
                for (int i = 0; i < xd.Length; i++) ss.Points.Add(new DataPoint(xd[i], yS[i]));

                var ns = new ScatterSeries
                {
                    Title = "Вузлові точки",
                    MarkerType = MarkerType.Circle,
                    MarkerSize = 6,
                    MarkerFill = OxyColors.White,
                    MarkerStroke = OxyColor.FromRgb(0xff, 0xd0, 0x00),
                    MarkerStrokeThickness = 1.5
                };
                for (int i = 0; i < xs.Length; i++)
                {
                    ns.Points.Add(new ScatterPoint(xs[i], ys[i]));
                    mainModel.Annotations.Add(new TextAnnotation
                    {
                        Text = $"({xs[i]:G4}; {ys[i]:G4})",
                        TextPosition = new DataPoint(xs[i], ys[i]),
                        TextHorizontalAlignment = HorizontalAlignment.Left,
                        TextVerticalAlignment = VerticalAlignment.Bottom,
                        Offset = new ScreenVector(6, -6),
                        FontSize = 10,
                        TextColor = OxyColor.FromRgb(0xff, 0xf0, 0xa0),
                        StrokeThickness = 0,
                    });
                }
                mainModel.Series.Add(ls);
                mainModel.Series.Add(ss);
                mainModel.Series.Add(ns);

                // Пунктирна вертикальна лінія на точці з найбільшою похибкою
                if (!double.IsNaN(maxAtX))
                {
                    mainModel.Annotations.Add(new LineAnnotation
                    {
                        Type = LineAnnotationType.Vertical,
                        X = maxAtX,
                        Color = OxyColor.FromArgb(200, 100, 220, 255),
                        LineStyle = LineStyle.Dash,
                        StrokeThickness = 1.5,
                        Text = $"max |L−S|\nx={maxAtX:G4}",
                        TextColor = OxyColor.FromArgb(200, 100, 220, 255),
                        FontSize = 10,
                        TextLinePosition = 0.97,
                    });
                }

                MainPlot = mainModel;

                // Графік 2: крива різниці
                var diffModel = CreatePlotModel("Різниця значень (Лагранж - Сплайн) у невузлових точках", "x", "L(x) − S(x)");
                var ds = new LineSeries { Title = "Лагранж - Сплайн", Color = OxyColor.FromRgb(0xff, 0x40, 0x40), StrokeThickness = 2 };
                for (int i = 0; i < xNon.Length; i++) ds.Points.Add(new DataPoint(xNon[i], diff[i]));
                diffModel.Annotations.Add(new LineAnnotation
                {
                    Type = LineAnnotationType.Horizontal,
                    Y = 0,
                    Color = OxyColor.FromArgb(160, 255, 255, 255),
                    LineStyle = LineStyle.Dash,
                    StrokeThickness = 1
                });

                // Та ж вертикальна лінія і на графіку різниці
                if (!double.IsNaN(maxAtX))
                {
                    diffModel.Annotations.Add(new LineAnnotation
                    {
                        Type = LineAnnotationType.Vertical,
                        X = maxAtX,
                        Color = OxyColor.FromArgb(200, 100, 220, 255),
                        LineStyle = LineStyle.Dash,
                        StrokeThickness = 1.5,
                        Text = $"x={maxAtX:G4}",
                        TextColor = OxyColor.FromArgb(200, 100, 220, 255),
                        FontSize = 10,
                        TextLinePosition = 0.97,
                    });
                }

                diffModel.Series.Add(ds);
                DiffPlot = diffModel;

                HasResult = true;
            }
            catch (Exception ex)
            {
                ErrorText = "  " + ex.Message;
                HasError = true;
            }
        }

        // Мітки осей додані як параметри
        private static PlotModel CreatePlotModel(string title, string xLabel = "x", string yLabel = "y")
        {
            var axisColor = OxyColor.FromRgb(0x84, 0x78, 0x9c);
            var zeroColor = OxyColor.FromRgb(0xff, 0xff, 0xff);
            var gridColor = OxyColor.FromArgb(60, 132, 120, 156);
            var textColor = OxyColor.FromRgb(0xc8, 0xbf, 0xdd);

            var model = new PlotModel
            {
                Title = title,
                TitleFontSize = 13,
                TitleColor = textColor,
                PlotAreaBorderColor = OxyColors.Transparent,
                Background = OxyColors.Transparent,
                TextColor = textColor,
                PlotType = PlotType.Cartesian,
            };

            model.Legends.Add(new Legend
            {
                LegendBackground = OxyColor.FromArgb(180, 30, 20, 50),
                LegendBorderThickness = 0,
                LegendTextColor = textColor,
                LegendFontSize = 11,
                LegendPosition = LegendPosition.TopRight
            });

            // Вісь X з міткою
            model.Axes.Add(new LinearAxis
            {
                Position = AxisPosition.Bottom,
                PositionAtZeroCrossing = true,
                AxislineStyle = LineStyle.Solid,
                AxislineColor = zeroColor,
                AxislineThickness = 1.5,
                TicklineColor = axisColor,
                MajorGridlineStyle = LineStyle.Dot,
                MajorGridlineColor = gridColor,
                TextColor = textColor,
                Title = xLabel,
                TitleColor = textColor,
                TitleFontSize = 12,
                TitleFontWeight = FontWeights.Bold,
            });

            // Вісь Y з міткою
            model.Axes.Add(new LinearAxis
            {
                Position = AxisPosition.Left,
                PositionAtZeroCrossing = true,
                AxislineStyle = LineStyle.Solid,
                AxislineColor = zeroColor,
                AxislineThickness = 1.5,
                TicklineColor = axisColor,
                MajorGridlineStyle = LineStyle.Dot,
                MajorGridlineColor = gridColor,
                TextColor = textColor,
                Title = yLabel,
                TitleColor = textColor,
                TitleFontSize = 12,
                TitleFontWeight = FontWeights.Bold,
            });

            return model;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}