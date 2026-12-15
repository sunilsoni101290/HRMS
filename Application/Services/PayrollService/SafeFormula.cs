using System.Globalization;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// Tiny arithmetic expression evaluator for component formulas. NO code execution, reflection or scripting:
    /// grammar = numbers, identifiers (component codes / built-ins), + - * / ( ), and MIN, MAX, ROUND, ABS.
    /// Example: "MIN(BASIC * 0.4, GROSS - BASIC)". Decimal arithmetic; unknown names and division by zero are errors.
    /// </summary>
    public static class SafeFormula
    {
        public const int MaxLength = 300;
        static readonly HashSet<string> Funcs = new(StringComparer.OrdinalIgnoreCase) { "MIN", "MAX", "ROUND", "ABS" };

        public static List<string> Validate(string? formula, IEnumerable<string> knownNames)
        {
            var errs = new List<string>();
            if (string.IsNullOrWhiteSpace(formula)) { errs.Add("Formula is required."); return errs; }
            if (formula.Length > MaxLength) { errs.Add($"Formula is longer than {MaxLength} characters."); return errs; }
            var known = new HashSet<string>(knownNames.Select(n => n.ToUpperInvariant()));
            try
            {
                var names = new List<string>();
                var p = new Parser(formula, null, names);
                p.ParseAll();
                foreach (var n in names.Distinct())
                    if (!known.Contains(n.ToUpperInvariant())) errs.Add($"Unknown name '{n}'.");
            }
            catch (FormatException ex) { errs.Add(ex.Message); }
            return errs;
        }

        public static decimal Evaluate(string formula, IDictionary<string, decimal> vars)
        {
            if (string.IsNullOrWhiteSpace(formula) || formula.Length > MaxLength) throw new FormatException("Invalid formula.");
            var map = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in vars) map[kv.Key] = kv.Value;
            return new Parser(formula, map, null).ParseAll();
        }

        sealed class Parser
        {
            readonly string _s; int _i; int _depth;
            readonly Dictionary<string, decimal>? _vars; readonly List<string>? _names;
            public Parser(string s, Dictionary<string, decimal>? vars, List<string>? names) { _s = s; _vars = vars; _names = names; }

            public decimal ParseAll()
            {
                var v = Expr();
                Skip(); if (_i < _s.Length) throw new FormatException($"Unexpected '{_s[_i]}' at position {_i + 1}.");
                return v;
            }
            void Skip() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }
            bool Eat(char c) { Skip(); if (_i < _s.Length && _s[_i] == c) { _i++; return true; } return false; }

            decimal Expr()
            {
                if (++_depth > 40) throw new FormatException("Formula is nested too deeply.");
                var v = Term();
                while (true)
                {
                    if (Eat('+')) v += Term(); else if (Eat('-')) v -= Term(); else break;
                }
                _depth--; return v;
            }
            decimal Term()
            {
                var v = Unary();
                while (true)
                {
                    if (Eat('*')) v *= Unary();
                    else if (Eat('/'))
                    {
                        var d = Unary();
                        if (_vars != null && d == 0m) throw new DivideByZeroException("Division by zero in formula.");
                        v = d == 0m ? 0m : v / d;
                    }
                    else break;
                }
                return v;
            }
            decimal Unary() { if (Eat('-')) return -Unary(); if (Eat('+')) return Unary(); return Primary(); }
            decimal Primary()
            {
                Skip();
                if (_i >= _s.Length) throw new FormatException("Formula ends unexpectedly.");
                char c = _s[_i];
                if (c == '(') { _i++; var v = Expr(); if (!Eat(')')) throw new FormatException("Missing ')'."); return v; }
                if (char.IsDigit(c) || c == '.')
                {
                    int st = _i; while (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] == '.')) _i++;
                    if (!decimal.TryParse(_s.AsSpan(st, _i - st), NumberStyles.Number, CultureInfo.InvariantCulture, out var n)) throw new FormatException("Invalid number.");
                    return n;
                }
                if (char.IsLetter(c) || c == '_')
                {
                    int st = _i; while (_i < _s.Length && (char.IsLetterOrDigit(_s[_i]) || _s[_i] == '_')) _i++;
                    string id = _s.Substring(st, _i - st);
                    if (Eat('('))
                    {
                        if (!Funcs.Contains(id)) throw new FormatException($"Unknown function '{id}'.");
                        var args = new List<decimal>();
                        if (!Eat(')')) { do args.Add(Expr()); while (Eat(',')); if (!Eat(')')) throw new FormatException("Missing ')'."); }
                        return Call(id.ToUpperInvariant(), args);
                    }
                    _names?.Add(id);
                    if (_vars == null) return 0m;
                    if (!_vars.TryGetValue(id, out var val)) throw new FormatException($"Unknown name '{id}'.");
                    return val;
                }
                throw new FormatException($"Unexpected '{c}' at position {_i + 1}.");
            }
            static decimal Call(string f, List<decimal> a)
            {
                switch (f)
                {
                    case "MIN": if (a.Count < 2) throw new FormatException("MIN needs 2 or more arguments."); return a.Min();
                    case "MAX": if (a.Count < 2) throw new FormatException("MAX needs 2 or more arguments."); return a.Max();
                    case "ABS": if (a.Count != 1) throw new FormatException("ABS needs 1 argument."); return Math.Abs(a[0]);
                    default:
                        if (a.Count < 1 || a.Count > 2) throw new FormatException("ROUND needs 1 or 2 arguments.");
                        int d = a.Count == 2 ? (int)a[1] : 0; if (d < 0 || d > 6) throw new FormatException("ROUND digits must be 0-6.");
                        return Math.Round(a[0], d, MidpointRounding.AwayFromZero);
                }
            }
        }
    }
}
