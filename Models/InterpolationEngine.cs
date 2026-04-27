using System;
using System.Collections.Generic;
using System.Linq;

namespace Lab4.Models
{
    public enum SplineType { Clamped, Natural }

    public class InterpolationEngine
    {
        // Поліном Лагранжа
        public static double Lagrange(double[] xs, double[] ys, double x)
        {
            int n = xs.Length;
            double result = 0.0;
            for (int i = 0; i < n; i++)
            {
                double li = 1.0;
                for (int j = 0; j < n; j++)
                {
                    if (j != i)
                        li *= (x - xs[j]) / (xs[i] - xs[j]);
                }
                result += ys[i] * li;
            }
            return result;
        }

        // Кубічний сплайн
        // Повертає коефіцієнти (s0, s1, s2, s3) для кожного інтервалу k,
        // де Sk(x) = ((s3*ω + s2)*ω + s1)*ω + s0,  ω = x - xk
        public static (double[] s0, double[] s1, double[] s2, double[] s3)
            BuildCubicSpline(double[] xs, double[] ys, SplineType type,
                             double dy0 = 0.0, double dyn = 0.0)
        {
            int N = xs.Length - 1; // кількість інтервалів
            double[] h = new double[N];
            double[] d = new double[N];
            for (int k = 0; k < N; k++)
            {
                h[k] = xs[k + 1] - xs[k];
                d[k] = (ys[k + 1] - ys[k]) / h[k];
            }

            // u[k] = 6*(d[k] - d[k-1]),  k=1..N-1
            double[] u = new double[N + 1];
            for (int k = 1; k < N; k++)
                u[k] = 6.0 * (d[k] - d[k - 1]);

            // Будуємо тридіагональну систему для m[1..N-1] (або m[0..N] для зімкненого сплайна)
            // Розв'язуємо для m[0..N], застосовуючи граничні умови
            double[] m = SolveForM(xs, ys, h, d, u, N, type, dy0, dyn);

            // Обчислюємо коефіцієнти сплайна
            double[] s0 = new double[N];
            double[] s1 = new double[N];
            double[] s2 = new double[N];
            double[] s3 = new double[N];

            for (int k = 0; k < N; k++)
            {
                s0[k] = ys[k];
                s1[k] = d[k] - h[k] * (2.0 * m[k] + m[k + 1]) / 6.0;
                s2[k] = m[k] / 2.0;
                s3[k] = (m[k + 1] - m[k]) / (6.0 * h[k]);
            }

            return (s0, s1, s2, s3);
        }

        private static double[] SolveForM(double[] xs, double[] ys,
            double[] h, double[] d, double[] u, int N,
            SplineType type, double dy0, double dyn)
        {
            double[] m = new double[N + 1];

            // Базова ініціалізація тридіагональної матриці для m[1..N-1]
            int sz = N - 1;
            double[] lo = new double[sz];   // Lower diagonal (нижня діагональ)
            double[] diag = new double[sz]; // Diagonal (головна діагональ)
            double[] hi = new double[sz];   // High (верхня діагональ)
            double[] rhs = new double[sz];  // Right Hand Side (права частина)

            for (int i = 0; i < sz; i++)
            {
                int k = i + 1;
                diag[i] = 2.0 * (h[k - 1] + h[k]);
                if (i > 0) lo[i] = h[k - 1];
                if (i < sz - 1) hi[i] = h[k];
                rhs[i] = u[k];
            }

            if (type == SplineType.Natural)
            {
                // m[0] = m[N] = 0; розв'язуємо N-1 рівнянь для m[1..N-1]
                m[0] = 0.0;
                m[N] = 0.0;
            }
            else // Зімкнений
            {
                // Підставляємо граничні умови в перший та останній рядки
                diag[0] = 1.5 * h[0] + 2.0 * h[1];
                rhs[0] = u[1] - 3.0 * (d[0] - dy0);

                diag[sz - 1] = 2.0 * h[N - 2] + 1.5 * h[N - 1];
                rhs[sz - 1] = u[N - 1] - 3.0 * (dyn - d[N - 1]);
            }

            double[] sol = ThomasAlgorithm(lo, diag, hi, rhs);
            for (int i = 0; i < sz; i++) m[i + 1] = sol[i];

            if (type == SplineType.Clamped)
            {
                // Відновлюємо m[0] та m[N]
                m[0] = 3.0 * (d[0] - dy0) / h[0] - m[1] / 2.0;
                m[N] = 3.0 * (dyn - d[N - 1]) / h[N - 1] - m[N - 1] / 2.0;
            }

            return m;
        }

        // Метод прогонки для тридіагональних систем
        private static double[] ThomasAlgorithm(double[] lo, double[] diag, double[] hi, double[] rhs)
        {
            int n = diag.Length;
            double[] x = new double[n];

            // Прямий хід
            hi[0] /= diag[0];
            rhs[0] /= diag[0];
            for (int i = 1; i < n; i++)
            {
                double w = diag[i] - lo[i] * hi[i - 1];
                hi[i] /= w;
                rhs[i] = (rhs[i] - lo[i] * rhs[i - 1]) / w;
            }

            // Зворотній хід
            x[n - 1] = rhs[n - 1];
            for (int i = n - 2; i >= 0; i--)
                x[i] = rhs[i] - hi[i] * x[i + 1];

            return x;
        }

        // Обчислення значення сплайна в точці x
        // Знаходить потрібний інтервал [xs[k], xs[k+1]] та обчислює методом Горнера
        public static double EvalSpline(double[] xs,
            double[] s0, double[] s1, double[] s2, double[] s3, double x)
        {
            int N = xs.Length - 1;

            int k = N - 1;
            for (int i = 0; i < N; i++)
            {
                if (x <= xs[i + 1]) { k = i; break; }
            }
            double w = x - xs[k];
            return ((s3[k] * w + s2[k]) * w + s1[k]) * w + s0[k];
        }

        // Генерація густої сітки точок оцінювання
        public static (double[] xDense, double[] yLagrange, double[] ySpline)
            GenerateCurves(double[] xs, double[] ys,
                           double[] s0, double[] s1, double[] s2, double[] s3,
                           double step = 0.2)
        {
            double xMin = xs[0], xMax = xs[^1];
            int count = (int)Math.Ceiling((xMax - xMin) / step) + 1;
            double[] xd = new double[count];
            double[] yL = new double[count];
            double[] yS = new double[count];

            for (int i = 0; i < count; i++)
            {
                double xv = Math.Min(xMin + i * step, xMax);
                xd[i] = xv;
                yL[i] = Lagrange(xs, ys, xv);
                yS[i] = EvalSpline(xs, s0, s1, s2, s3, xv);
            }
            return (xd, yL, yS);
        }

        // Різниця між поліномом та сплайном у не-вузлових точках
        public static (double[] xNonNode, double[] diff)
            DifferenceAtNonNodes(double[] xs, double[] ys,
                                  double[] s0, double[] s1, double[] s2, double[] s3,
                                  double step = 0.2)
        {
            var xNon = new List<double>();
            var diff = new List<double>();

            double xMin = xs[0], xMax = xs[^1];
            double x = xMin + step;
            while (x < xMax - 1e-9)
            {
                bool isNode = xs.Any(n => Math.Abs(x - n) < 1e-9);
                if (!isNode)
                {
                    double yL = Lagrange(xs, ys, x);
                    double yS = EvalSpline(xs, s0, s1, s2, s3, x);
                    xNon.Add(x);
                    diff.Add(yL - yS);
                }
                x += step;
            }
            return (xNon.ToArray(), diff.ToArray());
        }
    }
}