using System.Globalization;

namespace Calculator;

public enum AngleUnit { Degrees, Radians }

/// Движок калькулятора: хранит всё состояние и выполняет вычисления.
public sealed class CalculatorEngine
{
    public enum BinaryOp { Add, Sub, Mul, Div, Pow, Root, Mod }
    public enum UnaryOp
    {
        Square, Cube, Sqrt, Cbrt, Inv, Factorial, Abs, Floor,
        Ln, Exp, Log, Exp10, Log2,
        Sin, Cos, Tan, Asin, Acos, Atan,
        Sinh, Cosh, Tanh, Rand
    }

    public sealed record HistoryEntry(string Expression, string Result);

    private const int MaxDigits = 15;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private string _current = "0";
    private double? _acc;
    private BinaryOp? _pending;
    private bool _newEntry = true;   // следующая цифра начинает новое число
    private bool _unaryResult;       // текущее значение — результат унарной операции
    private BinaryOp? _lastOp;       // для повтора через "="
    private double? _lastOperand;

    public string Display { get; private set; } = "0";
    public string Expression { get; private set; } = "";
    public string? Error { get; private set; }
    public bool Second { get; private set; }
    public AngleUnit Angle { get; private set; } = AngleUnit.Degrees;
    public double MemoryValue { get; private set; }
    public bool HasMemory => MemoryValue != 0;
    public List<HistoryEntry> History { get; } = new();
    public bool HasHistory => History.Count > 0;

    // ---------- ввод ----------

    public void InputDigit(string d)
    {
        if (Error is not null) ClearAll();
        _unaryResult = false;
        if (_newEntry)
        {
            _current = d;
            _newEntry = false;
        }
        else
        {
            if (_current.Count(char.IsDigit) >= MaxDigits) return;
            _current = _current is "0" ? d : _current is "-0" ? "-" + d : _current + d;
        }
        Refresh();
    }

    public void InputDot()
    {
        if (Error is not null) ClearAll();
        _unaryResult = false;
        if (_newEntry)
        {
            _current = "0.";
            _newEntry = false;
        }
        else if (!_current.Contains('.'))
        {
            _current += ".";
        }
        Refresh();
    }

    public void ToggleSign()
    {
        if (Error is not null) return;
        if (_current.StartsWith('-')) _current = _current[1..];
        else if (_current != "0") _current = "-" + _current;
        Refresh();
    }

    public void Backspace()
    {
        if (Error is not null) { ClearAll(); return; }
        if (_newEntry) return;
        _current = _current.Length > 1 ? _current[..^1] : "0";
        if (_current is "" or "-") _current = "0";
        Refresh();
    }

    public void ClearAll()
    {
        _current = "0";
        _acc = null; _pending = null; _lastOp = null; _lastOperand = null;
        _newEntry = true; _unaryResult = false;
        Error = null; Expression = "";
        Refresh();
    }

    public void ClearEntry()
    {
        if (Error is not null) { ClearAll(); return; }
        _current = "0";
        _newEntry = true; _unaryResult = false;
        Refresh();
    }

    // ---------- бинарные операции ----------

    public void SetOperation(BinaryOp op)
    {
        if (Error is not null) return;
        if (_pending is not null && (!_newEntry || _unaryResult))
            EvaluatePending();
        if (Error is not null) return;
        _acc ??= ParseCurrent();
        _pending = op;
        _newEntry = true; _unaryResult = false;
        Expression = $"{Fmt(_acc.Value)} {Symbol(op)}";
        Refresh();
    }

    public void Equals()
    {
        if (Error is not null) return;
        if (_pending is null && _lastOp is null) return;

        BinaryOp op;
        double a, b;
        if (_pending is not null)
        {
            op = _pending.Value;
            a = _acc!.Value;
            b = _unaryResult ? ParseCurrent() : _newEntry ? a : ParseCurrent();
            _lastOp = op; _lastOperand = b;
        }
        else
        {
            op = _lastOp!.Value;
            a = ParseCurrent();
            b = _lastOperand!.Value;
        }

        double r = Calc(op, a, b);
        Expression = $"{Fmt(a)} {Symbol(op)} {Fmt(b)} =";
        _pending = null; _acc = null; _unaryResult = false; _newEntry = true;
        if (!CheckOp(op, a, b, r)) return;
        _current = r.ToString("G15", Inv);
        AddHistory($"{Fmt(a)} {Symbol(op)} {Fmt(b)}", FormatNumber(r));
        Refresh();
    }

    public void Percent()
    {
        if (Error is not null) return;
        double x = ParseCurrent();
        double v = _pending is BinaryOp.Add or BinaryOp.Sub
            ? (_acc ?? 0) * x / 100.0
            : x / 100.0;
        _current = v.ToString("G15", Inv);
        _newEntry = false; _unaryResult = false;
        Refresh();
    }

    private void EvaluatePending()
    {
        double a = _acc!.Value;
        double b = ParseCurrent();
        double r = Calc(_pending!.Value, a, b);
        if (!CheckOp(_pending.Value, a, b, r)) return;
        _acc = r;
        _current = r.ToString("G15", Inv);
        _unaryResult = true; // чтобы Equals взял именно это значение
    }

    private static double Calc(BinaryOp op, double a, double b) => op switch
    {
        BinaryOp.Add => a + b,
        BinaryOp.Sub => a - b,
        BinaryOp.Mul => a * b,
        BinaryOp.Div => a / b,
        BinaryOp.Mod => a % b,
        BinaryOp.Pow => Math.Pow(a, b),
        BinaryOp.Root => Math.Pow(b, 1.0 / a), // y√x — корень степени y из x
        _ => double.NaN
    };

    private bool CheckOp(BinaryOp op, double a, double b, double r)
    {
        if (op is BinaryOp.Div or BinaryOp.Mod && b == 0)
        {
            Fail("Деление на ноль невозможно");
            return false;
        }
        return Check(r);
    }

    private bool Check(double r)
    {
        string? msg = (double.IsNaN(r), double.IsInfinity(r)) switch
        {
            (true, _) => "Недопустимая операция",
            (_, true) => "Переполнение",
            _ => null
        };
        if (msg is null) return true;
        Fail(msg);
        return false;
    }

    private void Fail(string msg)
    {
        Error = msg;
        _current = "0";
        _acc = null; _pending = null;
        _newEntry = true; _unaryResult = false;
        Refresh();
    }

    // ---------- унарные операции ----------

    public void ApplyUnary(UnaryOp op)
    {
        if (Error is not null) return;
        if (op == UnaryOp.Rand)
        {
            Expression = "rand";
            SetCurrent(Random.Shared.NextDouble());
            _newEntry = true; _unaryResult = true;
            Refresh();
            return;
        }
        double x = ParseCurrent();
        double r = Compute(op, x);
        Expression = $"{Label(op)}({Fmt(x)})";
        if (!Check(r)) return;
        SetCurrent(r);
        _newEntry = true; _unaryResult = true;
        Refresh();
    }

    private double Compute(UnaryOp op, double x) => op switch
    {
        UnaryOp.Square => x * x,
        UnaryOp.Cube => x * x * x,
        UnaryOp.Sqrt => Math.Sqrt(x),
        UnaryOp.Cbrt => Math.Cbrt(x),
        UnaryOp.Inv => 1.0 / x,
        UnaryOp.Factorial => Factorial(x),
        UnaryOp.Abs => Math.Abs(x),
        UnaryOp.Floor => Math.Floor(x),
        UnaryOp.Ln => Math.Log(x),
        UnaryOp.Exp => Math.Exp(x),
        UnaryOp.Log => Math.Log10(x),
        UnaryOp.Exp10 => Math.Pow(10, x),
        UnaryOp.Log2 => Math.Log2(x),
        UnaryOp.Sin => Math.Sin(ToRad(x)),
        UnaryOp.Cos => Math.Cos(ToRad(x)),
        UnaryOp.Tan => Math.Tan(ToRad(x)),
        UnaryOp.Asin => FromRad(Math.Asin(x)),
        UnaryOp.Acos => FromRad(Math.Acos(x)),
        UnaryOp.Atan => FromRad(Math.Atan(x)),
        UnaryOp.Sinh => Math.Sinh(x),
        UnaryOp.Cosh => Math.Cosh(x),
        UnaryOp.Tanh => Math.Tanh(x),
        _ => double.NaN
    };

    private static double Factorial(double x)
    {
        if (x < 0 || x > 170 || x != Math.Floor(x)) return double.NaN;
        double r = 1;
        for (int i = 2; i <= (int)x; i++) r *= i;
        return r;
    }

    // ---------- константы и память ----------

    public void InsertPi() => InsertConstant(Math.PI, "π");
    public void InsertE() => InsertConstant(Math.E, "e");

    private void InsertConstant(double v, string name)
    {
        if (Error is not null) ClearAll();
        Expression = name;
        SetCurrent(v);
        _newEntry = true; _unaryResult = true;
        Refresh();
    }

    public void MemoryClear() { MemoryValue = 0; Refresh(); }

    public void MemoryRecall()
    {
        if (Error is not null) return;
        InsertConstant(MemoryValue, "MR");
    }

    public void MemoryStore()
    {
        if (Error is not null) return;
        MemoryValue = ParseCurrent();
        _newEntry = true;
        Refresh();
    }

    public void MemoryAdd()
    {
        if (Error is not null) return;
        MemoryValue += ParseCurrent();
        _newEntry = true;
        Refresh();
    }

    public void MemorySubtract()
    {
        if (Error is not null) return;
        MemoryValue -= ParseCurrent();
        _newEntry = true;
        Refresh();
    }

    // ---------- режимы ----------

    public void ToggleSecond() { Second = !Second; Refresh(); }

    public void ToggleAngle()
    {
        Angle = Angle == AngleUnit.Degrees ? AngleUnit.Radians : AngleUnit.Degrees;
        Refresh();
    }

    // ---------- журнал ----------

    private void AddHistory(string expr, string result)
    {
        History.Add(new HistoryEntry(expr, result));
        if (History.Count > 100) History.RemoveAt(0);
    }

    public void ClearHistory() { History.Clear(); Refresh(); }

    public void Reuse(HistoryEntry h)
    {
        if (Error is not null) ClearAll();
        _current = h.Result.Replace(" ", "");
        Expression = h.Expression;
        _newEntry = true; _unaryResult = true;
        Refresh();
    }

    // ---------- служебное ----------

    private double ToRad(double x) => Angle == AngleUnit.Degrees ? x * Math.PI / 180.0 : x;
    private double FromRad(double x) => Angle == AngleUnit.Degrees ? x * 180.0 / Math.PI : x;

    private double ParseCurrent() => double.Parse(_current, NumberStyles.Float, Inv);

    private void SetCurrent(double v) => _current = v.ToString("G15", Inv);

    private void Refresh() => Display = Error ?? Group(_current);

    private static string Fmt(double v) => FormatNumber(v);

    public static string FormatNumber(double v)
    {
        if (double.IsNaN(v)) return "Ошибка";
        if (double.IsInfinity(v)) return v > 0 ? "∞" : "-∞";
        double abs = Math.Abs(v);
        if (v != 0 && (abs >= 1e16 || abs < 1e-10))
            return v.ToString("0.##########E+0", Inv);
        return v.ToString("0.############", Inv);
    }

    private static string Group(string s)
    {
        if (s.Contains('E') || s.Contains('e')) return s;
        int dot = s.IndexOf('.');
        string intPart = dot < 0 ? s : s[..dot];
        string frac = dot < 0 ? "" : s[dot..];
        bool neg = intPart.StartsWith('-');
        if (neg) intPart = intPart[1..];
        for (int i = intPart.Length - 3; i > 0; i -= 3)
            intPart = intPart.Insert(i, " ");
        return (neg ? "-" : "") + intPart + frac;
    }

    private static string Symbol(BinaryOp op) => op switch
    {
        BinaryOp.Add => "+",
        BinaryOp.Sub => "−",
        BinaryOp.Mul => "×",
        BinaryOp.Div => "÷",
        BinaryOp.Pow => "^",
        BinaryOp.Root => "√",
        BinaryOp.Mod => "mod",
        _ => "?"
    };

    private string Label(UnaryOp op) => op switch
    {
        UnaryOp.Square => "sqr",
        UnaryOp.Cube => "cube",
        UnaryOp.Sqrt => "√",
        UnaryOp.Cbrt => "cbrt",
        UnaryOp.Inv => "1/",
        UnaryOp.Factorial => "fact",
        UnaryOp.Abs => "abs",
        UnaryOp.Floor => "floor",
        UnaryOp.Ln => "ln",
        UnaryOp.Exp => "exp",
        UnaryOp.Log => "log",
        UnaryOp.Exp10 => "10^",
        UnaryOp.Log2 => "log₂",
        UnaryOp.Sin => "sin",
        UnaryOp.Cos => "cos",
        UnaryOp.Tan => "tan",
        UnaryOp.Asin => "sin⁻¹",
        UnaryOp.Acos => "cos⁻¹",
        UnaryOp.Atan => "tan⁻¹",
        UnaryOp.Sinh => "sinh",
        UnaryOp.Cosh => "cosh",
        UnaryOp.Tanh => "tanh",
        _ => "?"
    };
}
