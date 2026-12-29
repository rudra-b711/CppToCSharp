using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter.Core
{
    /// <summary>
    /// Lightweight C++ preprocessor pass handling backslash line continuations,
    /// active/inactive conditional directives (#if expr, #ifdef, #ifndef, #elif, #else, #endif),
    /// safe function-like expression macro expansion, #include collection, and #define extraction
    /// while preserving line counts.
    /// </summary>
    public static class CppPreprocessor
    {
        private static readonly Regex IncludeRegex = new Regex(@"^\s*#\s*include\s+[<""]([^>""]+)[>""]", RegexOptions.Compiled);
        private static readonly Regex DefineFuncRegex = new Regex(@"^\s*#\s*define\s+([A-Za-z_]\w*)\(([^)]*)\)\s*(.*)$", RegexOptions.Compiled);
        private static readonly Regex DefineConstRegex = new Regex(@"^\s*#\s*define\s+([A-Za-z_]\w*)(?:\s+(.*))?$", RegexOptions.Compiled);
        private static readonly Regex IfdefRegex = new Regex(@"^\s*#\s*(ifdef|ifndef)\s+([A-Za-z_]\w*)", RegexOptions.Compiled);
        private static readonly Regex IfExprRegex = new Regex(@"^\s*#\s*(if|elif)\s+(.+)$", RegexOptions.Compiled);

        private static readonly HashSet<string> DoNotExpandFuncMacros = new HashSet<string>(StringComparer.Ordinal)
        {
            "ASSERT", "_ASSERT", "assert", "VERIFY", "TRACE",
            "FAILED", "SUCCEEDED", "min", "max",
            "BEGIN_COLUMN_MAP", "END_COLUMN_MAP", "COLUMN_ENTRY", "COLUMN_ENTRY_LENGTH",
            "COLUMN_ENTRY_STATUS", "COLUMN_ENTRY_LENGTH_STATUS", "COLUMN_ENTRY_EX",
            "BEGIN_MESSAGE_MAP", "END_MESSAGE_MAP",
            "DECLARE_DYNAMIC", "DECLARE_DYNCREATE", "DECLARE_SERIAL", "DECLARE_MESSAGE_MAP",
            "IMPLEMENT_DYNAMIC", "IMPLEMENT_DYNCREATE", "IMPLEMENT_SERIAL", "IMPLEMENT_OLECREATE",
            "AFX_MANAGE_STATE", "_T", "TEXT", "_TEXT", "A2T"
        };

        private enum BranchState
        {
            Active,
            Inactive,
            AlreadySatisfied
        }

        private class FuncMacroDef
        {
            public string[] ParamNames;
            public string Body;
        }

        public static string Preprocess(
            string normalizedCode,
            CppSourceUnit unit,
            bool collectFunctionMacros,
            IEnumerable<string> knownDefinedSymbols,
            out HashSet<string> definedSymbols)
        {
            return Preprocess(normalizedCode, unit, collectFunctionMacros, knownDefinedSymbols, null, out definedSymbols);
        }

        public static string Preprocess(
            string normalizedCode,
            CppSourceUnit unit,
            bool collectFunctionMacros,
            IEnumerable<string> knownDefinedSymbols,
            IEnumerable<CppMacroDefine> knownMacros,
            out HashSet<string> definedSymbols)
        {
            definedSymbols = new HashSet<string>(StringComparer.Ordinal)
            {
                "_WIN32",
                "WIN32",
                "__cplusplus"
            };
            var macroValues = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "_WIN32", "1" },
                { "WIN32", "1" },
                { "__cplusplus", "201103" }
            };
            var funcMacros = new Dictionary<string, FuncMacroDef>(StringComparer.Ordinal);

            if (knownMacros != null)
            {
                foreach (var km in knownMacros)
                {
                    if (km == null || string.IsNullOrWhiteSpace(km.Name)) continue;
                    definedSymbols.Add(km.Name);
                    if (km.IsFunctionLike && km.IsExpandedInline && !string.IsNullOrWhiteSpace(km.Body))
                    {
                        var pList = new List<string>();
                        if (!string.IsNullOrWhiteSpace(km.Parameters))
                        {
                            foreach (var p in km.Parameters.Split(','))
                            {
                                string pt = p.Trim();
                                if (!string.IsNullOrEmpty(pt)) pList.Add(pt);
                            }
                        }
                        funcMacros[km.Name] = new FuncMacroDef { ParamNames = pList.ToArray(), Body = km.Body };
                    }
                    else if (!km.IsFunctionLike && !string.IsNullOrWhiteSpace(km.Body))
                    {
                        macroValues[km.Name] = km.Body;
                    }
                }
            }

            if (knownDefinedSymbols != null)
            {
                foreach (var sym in knownDefinedSymbols)
                {
                    if (string.IsNullOrWhiteSpace(sym)) continue;
                    int eq = sym.IndexOf('=');
                    if (eq > 0)
                    {
                        string k = sym.Substring(0, eq).Trim();
                        string v = sym.Substring(eq + 1).Trim();
                        if (!string.IsNullOrEmpty(k))
                        {
                            definedSymbols.Add(k);
                            macroValues[k] = string.IsNullOrEmpty(v) ? "1" : v;
                        }
                    }
                    else
                    {
                        string k = sym.Trim();
                        definedSymbols.Add(k);
                        if (!macroValues.ContainsKey(k)) macroValues[k] = "1";
                    }
                }
            }

            if (string.IsNullOrEmpty(normalizedCode))
                return string.Empty;

            string[] lines = normalizedCode.Split('\n');
            var sb = new StringBuilder(normalizedCode.Length);
            var condStack = new Stack<BranchState>();

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.TrimStart();

                if (!trimmed.StartsWith("#"))
                {
                    if (IsCurrentlyActive(condStack))
                    {
                        string expandedLine = funcMacros.Count > 0 ? ExpandFuncMacrosOnLine(line, funcMacros) : line;
                        sb.AppendLine(expandedLine);
                    }
                    else
                    {
                        sb.AppendLine();
                    }
                    continue;
                }

                // Join backslash line continuations while preserving total line count
                var fullDirective = new StringBuilder(trimmed);
                int extraBlankLines = 0;
                while (fullDirective.ToString().TrimEnd().EndsWith("\\") && i + 1 < lines.Length)
                {
                    string cur = fullDirective.ToString().TrimEnd();
                    fullDirective.Clear();
                    fullDirective.Append(cur.Substring(0, cur.Length - 1));
                    fullDirective.Append(" ");
                    fullDirective.Append(lines[++i].Trim());
                    extraBlankLines++;
                }

                string directive = fullDirective.ToString();

                if (Regex.IsMatch(directive, @"^\s*#\s*endif\b"))
                {
                    if (condStack.Count > 0)
                        condStack.Pop();
                    AppendBlankLines(sb, 1 + extraBlankLines);
                    continue;
                }

                if (Regex.IsMatch(directive, @"^\s*#\s*else\b"))
                {
                    if (condStack.Count > 0)
                    {
                        BranchState top = condStack.Pop();
                        if (IsCurrentlyActive(condStack))
                            condStack.Push(top == BranchState.Inactive ? BranchState.Active : BranchState.AlreadySatisfied);
                        else
                            condStack.Push(BranchState.AlreadySatisfied);
                    }
                    AppendBlankLines(sb, 1 + extraBlankLines);
                    continue;
                }

                Match undefMatch = Regex.Match(directive, @"^\s*#\s*undef\s+([A-Za-z_]\w*)");
                if (undefMatch.Success)
                {
                    if (IsCurrentlyActive(condStack))
                    {
                        string uSym = undefMatch.Groups[1].Value;
                        definedSymbols.Remove(uSym);
                        macroValues.Remove(uSym);
                        funcMacros.Remove(uSym);
                    }
                    AppendBlankLines(sb, 1 + extraBlankLines);
                    continue;
                }

                Match ifdefMatch = IfdefRegex.Match(directive);
                if (ifdefMatch.Success)
                {
                    string kind = ifdefMatch.Groups[1].Value;
                    string sym = ifdefMatch.Groups[2].Value;
                    bool parentActive = IsCurrentlyActive(condStack);
                    if (!parentActive)
                    {
                        condStack.Push(BranchState.AlreadySatisfied);
                    }
                    else
                    {
                        bool isDefined = definedSymbols.Contains(sym);
                        bool takeBranch = (kind == "ifndef")
                            ? !isDefined
                            : (isDefined || !IsKnownFalseMacro(sym));
                        condStack.Push(takeBranch ? BranchState.Active : BranchState.Inactive);
                    }
                    AppendBlankLines(sb, 1 + extraBlankLines);
                    continue;
                }

                Match ifExprMatch = IfExprRegex.Match(directive);
                if (ifExprMatch.Success)
                {
                    string kind = ifExprMatch.Groups[1].Value;
                    string expr = StripDirectiveComment(ifExprMatch.Groups[2].Value).Trim();
                    bool eval = EvaluateCondition(expr, definedSymbols, macroValues);

                    if (kind == "if")
                    {
                        if (!IsCurrentlyActive(condStack))
                            condStack.Push(BranchState.AlreadySatisfied);
                        else
                            condStack.Push(eval ? BranchState.Active : BranchState.Inactive);
                    }
                    else // #elif
                    {
                        if (condStack.Count > 0)
                        {
                            BranchState top = condStack.Pop();
                            if (!IsCurrentlyActive(condStack) || top != BranchState.Inactive)
                                condStack.Push(BranchState.AlreadySatisfied);
                            else
                                condStack.Push(eval ? BranchState.Active : BranchState.Inactive);
                        }
                    }
                    AppendBlankLines(sb, 1 + extraBlankLines);
                    continue;
                }

                if (!IsCurrentlyActive(condStack))
                {
                    AppendBlankLines(sb, 1 + extraBlankLines);
                    continue;
                }

                if (unit != null)
                {
                    Match incMatch = IncludeRegex.Match(directive);
                    if (incMatch.Success)
                    {
                        string incVal = incMatch.Groups[1].Value.Trim();
                        if (!unit.Includes.Contains(incVal))
                            unit.Includes.Add(incVal);
                        AppendBlankLines(sb, 1 + extraBlankLines);
                        continue;
                    }

                    Match defFuncMatch = DefineFuncRegex.Match(directive);
                    if (defFuncMatch.Success)
                    {
                        string macroName = defFuncMatch.Groups[1].Value.Trim();
                        string rawParams = defFuncMatch.Groups[2].Value.Trim();
                        string bodyCode;
                        string commentPart = CppTextUtils.ExtractTrailingLineComment(defFuncMatch.Groups[3].Value, out bodyCode);
                        string cleanBody = bodyCode.Trim();
                        definedSymbols.Add(macroName);

                        bool canExpand = CanExpandFunctionMacro(macroName, rawParams, cleanBody);
                        if (canExpand)
                        {
                            var pList = new List<string>();
                            if (!string.IsNullOrWhiteSpace(rawParams))
                            {
                                foreach (var p in rawParams.Split(','))
                                {
                                    string pt = p.Trim();
                                    if (!string.IsNullOrEmpty(pt)) pList.Add(pt);
                                }
                            }
                            funcMacros[macroName] = new FuncMacroDef
                            {
                                ParamNames = pList.ToArray(),
                                Body = cleanBody
                            };
                        }
                        if (collectFunctionMacros)
                        {
                            unit.Macros.Add(new CppMacroDefine
                            {
                                Name = macroName,
                                Parameters = rawParams,
                                Body = cleanBody,
                                IsFunctionLike = true,
                                IsExpandedInline = canExpand,
                                Comment = commentPart.Trim()
                            });
                        }
                        AppendBlankLines(sb, 1 + extraBlankLines);
                        continue;
                    }

                    Match defConstMatch = DefineConstRegex.Match(directive);
                    if (defConstMatch.Success)
                    {
                        string name = defConstMatch.Groups[1].Value.Trim();
                        definedSymbols.Add(name);

                        string valRaw = defConstMatch.Groups[2].Success ? defConstMatch.Groups[2].Value : string.Empty;
                        string bodyCode;
                        string commentPart = CppTextUtils.ExtractTrailingLineComment(valRaw, out bodyCode);
                        bodyCode = bodyCode.Trim();
                        macroValues[name] = string.IsNullOrEmpty(bodyCode) ? "1" : bodyCode;

                        if (!string.IsNullOrEmpty(bodyCode)
                            && !string.Equals(name, "new", StringComparison.Ordinal)
                            && !string.Equals(bodyCode, "DEBUG_NEW", StringComparison.Ordinal))
                        {
                            bool exists = false;
                            foreach (var existing in unit.Macros)
                            {
                                if (string.Equals(existing.Name, name, StringComparison.Ordinal))
                                {
                                    exists = true;
                                    break;
                                }
                            }
                            if (!exists)
                            {
                                unit.Macros.Add(new CppMacroDefine
                                {
                                    Name = name,
                                    Body = bodyCode,
                                    IsFunctionLike = false,
                                    Comment = commentPart.Trim()
                                });
                            }
                        }
                    }
                }

                AppendBlankLines(sb, 1 + extraBlankLines);
            }

            return sb.ToString();
        }

        private static bool CanExpandFunctionMacro(string name, string rawParams, string body)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(body)) return false;
            if (DoNotExpandFuncMacros.Contains(name)) return false;
            if (rawParams.Contains("...")) return false;
            if (body.Contains(";") || body.Contains("{") || body.Contains("}") || body.Contains("#")) return false;
            if (Regex.IsMatch(body, @"\b(do|while|for|if|else|switch|return|__asm)\b")) return false;
            return true;
        }

        private static string ExpandFuncMacrosOnLine(string line, Dictionary<string, FuncMacroDef> funcMacros)
        {
            if (string.IsNullOrEmpty(line) || funcMacros.Count == 0) return line;
            string current = line;
            for (int pass = 0; pass < 4; pass++)
            {
                bool changed = false;
                int pos = 0;
                var sb = new StringBuilder(current.Length);
                while (pos < current.Length)
                {
                    Match m = Regex.Match(current.Substring(pos), @"\b([A-Za-z_]\w*)\s*\(");
                    if (!m.Success)
                    {
                        sb.Append(current.Substring(pos));
                        break;
                    }

                    int absMatchIdx = pos + m.Index;
                    string macroName = m.Groups[1].Value;
                    FuncMacroDef def;
                    if (!funcMacros.TryGetValue(macroName, out def)
                        || CppTextUtils.IsInsideCommentOrString(current, absMatchIdx)
                        || (absMatchIdx > 0 && current[absMatchIdx - 1] == '.'))
                    {
                        int advance = absMatchIdx + m.Length;
                        sb.Append(current, pos, advance - pos);
                        pos = advance;
                        continue;
                    }

                    int openParen = absMatchIdx + m.Length - 1;
                    int closeParen = CppTextUtils.FindMatchingDelimiter(current, openParen, '(', ')');
                    if (closeParen < 0)
                    {
                        sb.Append(current.Substring(pos));
                        break;
                    }

                    string argsRaw = current.Substring(openParen + 1, closeParen - openParen - 1);
                    var args = string.IsNullOrWhiteSpace(argsRaw)
                        ? new List<string>()
                        : CppTextUtils.SplitTopLevel(argsRaw, ',', false);

                    if (args.Count != def.ParamNames.Length)
                    {
                        int advance = closeParen + 1;
                        sb.Append(current, pos, advance - pos);
                        pos = advance;
                        continue;
                    }

                    string expanded = def.Body;
                    for (int pi = 0; pi < def.ParamNames.Length; pi++)
                    {
                        string pName = def.ParamNames[pi];
                        string pVal = args[pi].Trim();
                        expanded = CppTextUtils.ReplaceOutsideStringsAndComments(expanded, @"\b" + Regex.Escape(pName) + @"\b", _ => pVal);
                    }

                    sb.Append(current, pos, absMatchIdx - pos);
                    sb.Append(expanded);
                    pos = closeParen + 1;
                    changed = true;
                }

                current = sb.ToString();
                if (!changed) break;
            }
            return current;
        }

        private static bool IsCurrentlyActive(Stack<BranchState> stack)
        {
            foreach (var state in stack)
            {
                if (state != BranchState.Active)
                    return false;
            }
            return true;
        }

        private static void AppendBlankLines(StringBuilder sb, int count)
        {
            for (int k = 0; k < count; k++)
                sb.AppendLine();
        }

        private static bool IsKnownFalseMacro(string sym)
        {
            return sym == "__linux__" || sym == "__APPLE__" || sym == "__GNUC__" || sym == "_MAC" || sym == "MACOS";
        }

        private static string StripDirectiveComment(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string codePart;
            CppTextUtils.ExtractTrailingLineComment(text, out codePart);
            return Regex.Replace(codePart, @"/\*[\s\S]*?\*/", " ").Trim();
        }

        private static bool EvaluateCondition(string expr, HashSet<string> definedSymbols, Dictionary<string, string> macroValues)
        {
            if (string.IsNullOrWhiteSpace(expr)) return false;
            try
            {
                var eval = new PreprocExprEvaluator(expr, definedSymbols, macroValues);
                long result = eval.ParseExpression();
                return result != 0;
            }
            catch
            {
                return false;
            }
        }

        private class PreprocExprEvaluator
        {
            private readonly string _src;
            private readonly HashSet<string> _defined;
            private readonly Dictionary<string, string> _values;
            private int _pos;

            public PreprocExprEvaluator(string src, HashSet<string> defined, Dictionary<string, string> values)
            {
                _src = src ?? string.Empty;
                _defined = defined;
                _values = values;
            }

            public long ParseExpression()
            {
                return ParseTernary();
            }

            private long ParseTernary()
            {
                long cond = ParseLogicalOr();
                SkipSpaces();
                if (Match('?'))
                {
                    long tVal = ParseExpression();
                    SkipSpaces();
                    Match(':');
                    long fVal = ParseTernary();
                    return cond != 0 ? tVal : fVal;
                }
                return cond;
            }

            private long ParseLogicalOr()
            {
                long left = ParseLogicalAnd();
                while (true)
                {
                    SkipSpaces();
                    if (Match("||"))
                    {
                        long right = ParseLogicalAnd();
                        left = (left != 0 || right != 0) ? 1 : 0;
                    }
                    else break;
                }
                return left;
            }

            private long ParseLogicalAnd()
            {
                long left = ParseBitOr();
                while (true)
                {
                    SkipSpaces();
                    if (Match("&&"))
                    {
                        long right = ParseBitOr();
                        left = (left != 0 && right != 0) ? 1 : 0;
                    }
                    else break;
                }
                return left;
            }

            private long ParseBitOr()
            {
                long left = ParseBitXor();
                while (true)
                {
                    SkipSpaces();
                    if (Peek() == '|' && Peek(1) != '|') { _pos++; left |= ParseBitXor(); }
                    else break;
                }
                return left;
            }

            private long ParseBitXor()
            {
                long left = ParseBitAnd();
                while (true)
                {
                    SkipSpaces();
                    if (Match('^')) left ^= ParseBitAnd();
                    else break;
                }
                return left;
            }

            private long ParseBitAnd()
            {
                long left = ParseEquality();
                while (true)
                {
                    SkipSpaces();
                    if (Peek() == '&' && Peek(1) != '&') { _pos++; left &= ParseEquality(); }
                    else break;
                }
                return left;
            }

            private long ParseEquality()
            {
                long left = ParseRelational();
                while (true)
                {
                    SkipSpaces();
                    if (Match("==")) left = (left == ParseRelational()) ? 1 : 0;
                    else if (Match("!=")) left = (left != ParseRelational()) ? 1 : 0;
                    else break;
                }
                return left;
            }

            private long ParseRelational()
            {
                long left = ParseShift();
                while (true)
                {
                    SkipSpaces();
                    if (Match("<=")) left = (left <= ParseShift()) ? 1 : 0;
                    else if (Match(">=")) left = (left >= ParseShift()) ? 1 : 0;
                    else if (Peek() == '<' && Peek(1) != '<') { _pos++; left = (left < ParseShift()) ? 1 : 0; }
                    else if (Peek() == '>' && Peek(1) != '>') { _pos++; left = (left > ParseShift()) ? 1 : 0; }
                    else break;
                }
                return left;
            }

            private long ParseShift()
            {
                long left = ParseAdditive();
                while (true)
                {
                    SkipSpaces();
                    if (Match("<<")) left <<= (int)ParseAdditive();
                    else if (Match(">>")) left >>= (int)ParseAdditive();
                    else break;
                }
                return left;
            }

            private long ParseAdditive()
            {
                long left = ParseMultiplicative();
                while (true)
                {
                    SkipSpaces();
                    if (Match('+')) left += ParseMultiplicative();
                    else if (Match('-')) left -= ParseMultiplicative();
                    else break;
                }
                return left;
            }

            private long ParseMultiplicative()
            {
                long left = ParseUnary();
                while (true)
                {
                    SkipSpaces();
                    if (Match('*')) left *= ParseUnary();
                    else if (Match('/')) { long d = ParseUnary(); left = d != 0 ? left / d : 0; }
                    else if (Match('%')) { long d = ParseUnary(); left = d != 0 ? left % d : 0; }
                    else break;
                }
                return left;
            }

            private long ParseUnary()
            {
                SkipSpaces();
                if (Match('!')) return ParseUnary() == 0 ? 1 : 0;
                if (Match('~')) return ~ParseUnary();
                if (Match('+')) return ParseUnary();
                if (Match('-')) return -ParseUnary();
                return ParsePrimary();
            }

            private long ParsePrimary()
            {
                SkipSpaces();
                if (Match('('))
                {
                    long val = ParseExpression();
                    SkipSpaces();
                    Match(')');
                    return val;
                }

                if (_pos < _src.Length && char.IsDigit(_src[_pos]))
                {
                    int start = _pos;
                    if (Peek() == '0' && (Peek(1) == 'x' || Peek(1) == 'X'))
                    {
                        _pos += 2;
                        int hStart = _pos;
                        while (_pos < _src.Length && IsHex(_src[_pos])) _pos++;
                        string hexStr = _src.Substring(hStart, _pos - hStart);
                        ConsumeIntSuffix();
                        long hVal;
                        return long.TryParse(hexStr, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hVal) ? hVal : 0;
                    }
                    while (_pos < _src.Length && char.IsDigit(_src[_pos])) _pos++;
                    string numStr = _src.Substring(start, _pos - start);
                    ConsumeIntSuffix();
                    long decVal;
                    return long.TryParse(numStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out decVal) ? decVal : 0;
                }

                if (_pos < _src.Length && (char.IsLetter(_src[_pos]) || _src[_pos] == '_'))
                {
                    int start = _pos;
                    while (_pos < _src.Length && (char.IsLetterOrDigit(_src[_pos]) || _src[_pos] == '_')) _pos++;
                    string ident = _src.Substring(start, _pos - start);

                    if (ident == "defined")
                    {
                        SkipSpaces();
                        bool hasParen = Match('(');
                        SkipSpaces();
                        int sStart = _pos;
                        while (_pos < _src.Length && (char.IsLetterOrDigit(_src[_pos]) || _src[_pos] == '_')) _pos++;
                        string targetSym = _src.Substring(sStart, _pos - sStart);
                        if (hasParen) { SkipSpaces(); Match(')'); }
                        return _defined.Contains(targetSym) ? 1 : 0;
                    }

                    if (string.Equals(ident, "true", StringComparison.OrdinalIgnoreCase)) return 1;
                    if (string.Equals(ident, "false", StringComparison.OrdinalIgnoreCase)) return 0;

                    if (!_defined.Contains(ident)) return 0;
                    string rawVal;
                    if (_values.TryGetValue(ident, out rawVal) && !string.IsNullOrWhiteSpace(rawVal) && rawVal != ident)
                    {
                        try
                        {
                            return new PreprocExprEvaluator(rawVal, _defined, _values).ParseExpression();
                        }
                        catch { return 1; }
                    }
                    return 1;
                }

                return 0;
            }

            private void ConsumeIntSuffix()
            {
                while (_pos < _src.Length && (_src[_pos] == 'u' || _src[_pos] == 'U' || _src[_pos] == 'l' || _src[_pos] == 'L'))
                    _pos++;
            }

            private static bool IsHex(char c)
            {
                return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            }

            private void SkipSpaces()
            {
                while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos])) _pos++;
            }

            private char Peek(int offset = 0)
            {
                int idx = _pos + offset;
                return idx < _src.Length ? _src[idx] : '\0';
            }

            private bool Match(char c)
            {
                if (_pos < _src.Length && _src[_pos] == c) { _pos++; return true; }
                return false;
            }

            private bool Match(string s)
            {
                if (_pos + s.Length <= _src.Length && _src.Substring(_pos, s.Length) == s)
                {
                    _pos += s.Length;
                    return true;
                }
                return false;
            }
        }
    }
}
