using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CppToCSharpConverter.Core
{
    public static class CppTextUtils
    {
        private static readonly HashSet<string> CSharpReservedKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
            "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
            "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
            "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
            "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
            "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
            "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
            "void", "volatile", "while"
        };

        public static string NormalizeLineEndings(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace("\r\n", "\n").Replace("\r", "\n");
        }

        public static string SanitizeIdentifier(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return name;
            string trimmed = name.Trim();
            if (CSharpReservedKeywords.Contains(trimmed))
                return "@" + trimmed;
            return trimmed;
        }

        public static string MakeValidCSharpClassName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "ConvertedUnit";
            var sb = new StringBuilder();
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsLetterOrDigit(c) || c == '_')
                    sb.Append(c);
                else
                    sb.Append('_');
            }
            string res = sb.ToString();
            if (res.Length == 0 || char.IsDigit(res[0]))
                res = "_" + res;
            return SanitizeIdentifier(res);
        }

        public static string GetRelativePath(string baseFolder, string targetPath)
        {
            if (string.IsNullOrEmpty(baseFolder) || string.IsNullOrEmpty(targetPath))
                return targetPath ?? string.Empty;

            string fullBase = Path.GetFullPath(baseFolder);
            if (!fullBase.EndsWith(Path.DirectorySeparatorChar.ToString()))
                fullBase += Path.DirectorySeparatorChar;
            string fullTarget = Path.GetFullPath(targetPath);

            Uri baseUri = new Uri(fullBase);
            Uri targetUri = new Uri(fullTarget);
            Uri relUri = baseUri.MakeRelativeUri(targetUri);
            string rel = Uri.UnescapeDataString(relUri.ToString());
            return rel.Replace('/', Path.DirectorySeparatorChar);
        }

        /// <summary>
        /// Checks whether index is preceded/followed as a C++14 digit separator (e.g. 1'000'000) rather than a char literal.
        /// </summary>
        private static bool IsDigitSeparator(string text, int index)
        {
            if (index <= 0 || index + 1 >= text.Length) return false;
            return IsHexDigit(text[index - 1]) && IsHexDigit(text[index + 1]);
        }

        private static bool IsHexDigit(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }

        /// <summary>
        /// Checks if text[index] starts a C++11 raw string literal (R"delim(...)delim") and returns the closing quote index, or -1.
        /// </summary>
        private static int FindRawStringEnd(string text, int index)
        {
            if (index + 2 >= text.Length || text[index] != 'R' || text[index + 1] != '"')
                return -1;

            int parenOpen = text.IndexOf('(', index + 2);
            if (parenOpen < 0) return -1;

            string delim = text.Substring(index + 2, parenOpen - (index + 2));
            if (delim.Length > 16 || delim.IndexOfAny(new[] { ' ', '\t', '\r', '\n', '(', ')', '\\' }) >= 0)
                return -1;

            string terminator = ")" + delim + "\"";
            int endIdx = text.IndexOf(terminator, parenOpen + 1, StringComparison.Ordinal);
            if (endIdx < 0) return text.Length - 1;
            return endIdx + terminator.Length - 1;
        }

        /// <summary>
        /// Strips C++ wide/UTF string and char literal prefixes (L"...", u8"...", u"...", U"...", L'...')
        /// and converts C++11 raw string literals R"delim(...)delim" into C# verbatim strings @"...".
        /// </summary>
        public static string NormalizeCppStringAndCharLiterals(string code)
        {
            if (string.IsNullOrEmpty(code)) return code;
            var sb = new StringBuilder(code.Length);
            bool inStr = false, inChar = false, inLine = false, inBlock = false;

            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                char next = (i + 1 < code.Length) ? code[i + 1] : '\0';

                if (inLine) { sb.Append(c); if (c == '\n') inLine = false; continue; }
                if (inBlock) { sb.Append(c); if (c == '*' && next == '/') { sb.Append(next); i++; inBlock = false; } continue; }
                if (inStr)
                {
                    if (c == '\\' && i + 1 < code.Length)
                    {
                        if (code[i + 1] == '?')
                        {
                            sb.Append('?');
                            i++;
                            continue;
                        }
                        sb.Append(c);
                        sb.Append(code[++i]);
                        continue;
                    }
                    sb.Append(c);
                    if (c == '"') inStr = false;
                    continue;
                }
                if (inChar)
                {
                    if (c == '\\' && i + 1 < code.Length)
                    {
                        if (code[i + 1] == '?')
                        {
                            sb.Append('?');
                            i++;
                            continue;
                        }
                        sb.Append(c);
                        sb.Append(code[++i]);
                        continue;
                    }
                    sb.Append(c);
                    if (c == '\'') inChar = false;
                    continue;
                }

                if (c == '/' && next == '/') { inLine = true; sb.Append(c); sb.Append(next); i++; continue; }
                if (c == '/' && next == '*') { inBlock = true; sb.Append(c); sb.Append(next); i++; continue; }

                // Handle C++ address-of string literal element: & "literal" [0] or & L"literal" [0] -> "literal"
                if (c == '&' && next != '&' && (i == 0 || code[i - 1] != '&'))
                {
                    int strStart = i + 1;
                    while (strStart < code.Length && char.IsWhiteSpace(code[strStart])) strStart++;
                    int quoteStart = strStart;
                    if (strStart + 1 < code.Length && (code[strStart] == 'L' || code[strStart] == 'u' || code[strStart] == 'U') && code[strStart + 1] == '"')
                        quoteStart = strStart + 1;
                    else if (strStart + 2 < code.Length && code[strStart] == 'u' && code[strStart + 1] == '8' && code[strStart + 2] == '"')
                        quoteStart = strStart + 2;

                    if (quoteStart < code.Length && code[quoteStart] == '"')
                    {
                        int qEnd = quoteStart + 1;
                        while (qEnd < code.Length)
                        {
                            if (code[qEnd] == '\\' && qEnd + 1 < code.Length) { qEnd += 2; continue; }
                            if (code[qEnd] == '"') break;
                            qEnd++;
                        }
                        if (qEnd < code.Length && code[qEnd] == '"')
                        {
                            int after = qEnd + 1;
                            while (after < code.Length && char.IsWhiteSpace(code[after])) after++;
                            if (after < code.Length && code[after] == '[')
                            {
                                int bIdx = after + 1;
                                while (bIdx < code.Length && char.IsWhiteSpace(code[bIdx])) bIdx++;
                                if (bIdx < code.Length && code[bIdx] == '0')
                                {
                                    bIdx++;
                                    while (bIdx < code.Length && char.IsWhiteSpace(code[bIdx])) bIdx++;
                                    if (bIdx < code.Length && code[bIdx] == ']')
                                    {
                                        sb.Append(code, quoteStart, qEnd - quoteStart + 1);
                                        i = bIdx;
                                        continue;
                                    }
                                }
                            }
                        }
                    }
                }

                bool atIdentBoundary = (i == 0 || (!char.IsLetterOrDigit(code[i - 1]) && code[i - 1] != '_'));
                if (atIdentBoundary)
                {
                    // Check u8R"...", uR"...", UR"...", LR"...", R"..."
                    int rOffset = -1;
                    if (c == 'R' && next == '"') rOffset = i;
                    else if ((c == 'L' || c == 'u' || c == 'U') && next == 'R' && i + 2 < code.Length && code[i + 2] == '"') rOffset = i + 1;
                    else if (c == 'u' && next == '8' && i + 3 < code.Length && code[i + 2] == 'R' && code[i + 3] == '"') rOffset = i + 2;

                    if (rOffset >= 0)
                    {
                        int rawEnd = FindRawStringEnd(code, rOffset);
                        if (rawEnd > rOffset)
                        {
                            int parenOpen = code.IndexOf('(', rOffset + 2);
                            int contentStart = parenOpen + 1;
                            int delimLen = parenOpen - (rOffset + 2);
                            int contentLen = rawEnd - (delimLen + 1) - contentStart;
                            string rawContent = contentLen > 0 ? code.Substring(contentStart, contentLen) : string.Empty;
                            sb.Append("@\"");
                            sb.Append(rawContent.Replace("\"", "\"\""));
                            sb.Append("\"");
                            i = rawEnd;
                            continue;
                        }
                    }

                    // Check wide/UTF prefixes L"...", u"...", U"...", u8"...", L'...'
                    if ((c == 'L' || c == 'u' || c == 'U') && (next == '"' || next == '\''))
                        continue;
                    if (c == 'u' && next == '8' && i + 2 < code.Length && (code[i + 2] == '"' || code[i + 2] == '\''))
                    {
                        i++;
                        continue;
                    }
                }

                if (c == '"') { inStr = true; sb.Append(c); continue; }
                if (c == '\'' && !IsDigitSeparator(code, i))
                {
                    int charEnd = FindCharLiteralEnd(code, i);
                    if (charEnd > i + 1)
                    {
                        string innerChar = code.Substring(i + 1, charEnd - i - 1);
                        if (innerChar.Length > 1 && innerChar[0] != '\\')
                        {
                            sb.Append('"');
                            sb.Append(innerChar.Replace("\"", "\\\""));
                            sb.Append('"');
                            i = charEnd;
                            continue;
                        }
                    }
                    inChar = true;
                    sb.Append(c);
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static int FindCharLiteralEnd(string text, int quoteStart)
        {
            for (int j = quoteStart + 1; j < text.Length; j++)
            {
                if (text[j] == '\n' || text[j] == '\r') return -1;
                if (text[j] == '\\') { j++; continue; }
                if (text[j] == '\'') return j;
            }
            return -1;
        }

        public static bool IsInsideCommentOrString(string text, int targetIndex)
        {
            bool inStr = false, inChar = false, inLine = false, inBlock = false;
            int limit = Math.Min(targetIndex, text.Length);
            for (int i = 0; i < limit; i++)
            {
                char c = text[i];
                char next = (i + 1 < text.Length) ? text[i + 1] : '\0';
                if (inLine) { if (c == '\n') inLine = false; continue; }
                if (inBlock) { if (c == '*' && next == '/') { inBlock = false; i++; } continue; }
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (inChar) { if (c == '\\') i++; else if (c == '\'') inChar = false; continue; }
                if (c == '/' && next == '/') { inLine = true; i++; continue; }
                if (c == '/' && next == '*') { inBlock = true; i++; continue; }
                if (c == 'R' && next == '"')
                {
                    int rawEnd = FindRawStringEnd(text, i);
                    if (rawEnd >= 0)
                    {
                        if (targetIndex <= rawEnd) return true;
                        i = rawEnd;
                        continue;
                    }
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '\'' && !IsDigitSeparator(text, i)) { inChar = true; continue; }
            }
            return inStr || inChar || inLine || inBlock;
        }

        /// <summary>
        /// Strips // and /* */ comments while preserving string/char literals and line count.
        /// </summary>
        public static string StripComments(string code, bool preserveNewlines)
        {
            if (string.IsNullOrEmpty(code)) return string.Empty;
            var sb = new StringBuilder(code.Length);
            bool inString = false;
            bool inChar = false;
            bool inLineComment = false;
            bool inBlockComment = false;

            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                char next = (i + 1 < code.Length) ? code[i + 1] : '\0';

                if (inLineComment)
                {
                    if (c == '\n')
                    {
                        inLineComment = false;
                        sb.Append('\n');
                    }
                    continue;
                }

                if (inBlockComment)
                {
                    if (c == '*' && next == '/')
                    {
                        inBlockComment = false;
                        i++;
                    }
                    else if (c == '\n' && preserveNewlines)
                    {
                        sb.Append('\n');
                    }
                    continue;
                }

                if (inString)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < code.Length)
                    {
                        sb.Append(code[++i]);
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }
                    continue;
                }

                if (inChar)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < code.Length)
                    {
                        sb.Append(code[++i]);
                    }
                    else if (c == '\'')
                    {
                        inChar = false;
                    }
                    continue;
                }

                if (c == '/' && next == '/')
                {
                    inLineComment = true;
                    i++;
                    continue;
                }

                if (c == '/' && next == '*')
                {
                    inBlockComment = true;
                    i++;
                    continue;
                }

                if (c == 'R' && next == '"')
                {
                    int rawEnd = FindRawStringEnd(code, i);
                    if (rawEnd >= i)
                    {
                        sb.Append(code, i, rawEnd - i + 1);
                        i = rawEnd;
                        continue;
                    }
                }

                if (c == '"') inString = true;
                else if (c == '\'' && !IsDigitSeparator(code, i)) inChar = true;

                sb.Append(c);
            }

            return sb.ToString();
        }

        /// <summary>
        /// Finds the index of the matching closing delimiter starting at openIndex.
        /// Respects comments and string/char literals.
        /// </summary>
        public static int FindMatchingDelimiter(string text, int openIndex, char openChar, char closeChar)
        {
            if (string.IsNullOrEmpty(text) || openIndex < 0 || openIndex >= text.Length || text[openIndex] != openChar)
                return -1;

            int depth = 0;
            bool inString = false;
            bool inChar = false;
            bool inLineComment = false;
            bool inBlockComment = false;

            for (int i = openIndex; i < text.Length; i++)
            {
                char c = text[i];
                char next = (i + 1 < text.Length) ? text[i + 1] : '\0';

                if (inLineComment)
                {
                    if (c == '\n') inLineComment = false;
                    continue;
                }
                if (inBlockComment)
                {
                    if (c == '*' && next == '/') { inBlockComment = false; i++; }
                    continue;
                }
                if (inString)
                {
                    if (c == '\\') i++;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (inChar)
                {
                    if (c == '\\') i++;
                    else if (c == '\'') inChar = false;
                    continue;
                }

                if (c == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (c == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (c == 'R' && next == '"')
                {
                    int rawEnd = FindRawStringEnd(text, i);
                    if (rawEnd >= i) { i = rawEnd; continue; }
                }
                if (c == '"') { inString = true; continue; }
                if (c == '\'' && !IsDigitSeparator(text, i)) { inChar = true; continue; }

                if (c == openChar) depth++;
                else if (c == closeChar)
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// Splits text by delimiter at nesting depth 0 (outside (), {}, [], balanced <>, strings, comments).
        /// </summary>
        public static List<string> SplitTopLevel(string text, char delimiter, bool respectAngles)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(text)) return result;

            HashSet<int> validAnglePositions = respectAngles ? FindMatchedAnglePositions(text) : null;

            int parenDepth = 0;
            int braceDepth = 0;
            int bracketDepth = 0;
            int angleDepth = 0;
            bool inString = false;
            bool inChar = false;
            bool inLineComment = false;
            bool inBlockComment = false;
            int start = 0;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                char next = (i + 1 < text.Length) ? text[i + 1] : '\0';

                if (inLineComment)
                {
                    if (c == '\n') inLineComment = false;
                    continue;
                }
                if (inBlockComment)
                {
                    if (c == '*' && next == '/') { inBlockComment = false; i++; }
                    continue;
                }
                if (inString)
                {
                    if (c == '\\') i++;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (inChar)
                {
                    if (c == '\\') i++;
                    else if (c == '\'') inChar = false;
                    continue;
                }

                if (c == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (c == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (c == 'R' && next == '"')
                {
                    int rawEnd = FindRawStringEnd(text, i);
                    if (rawEnd >= i) { i = rawEnd; continue; }
                }
                if (c == '"') { inString = true; continue; }
                if (c == '\'' && !IsDigitSeparator(text, i)) { inChar = true; continue; }

                if (c == '(') parenDepth++;
                else if (c == ')' && parenDepth > 0) parenDepth--;
                else if (c == '{') braceDepth++;
                else if (c == '}' && braceDepth > 0) braceDepth--;
                else if (c == '[') bracketDepth++;
                else if (c == ']' && bracketDepth > 0) bracketDepth--;
                else if (validAnglePositions != null && validAnglePositions.Contains(i))
                {
                    if (c == '<') angleDepth++;
                    else if (c == '>' && angleDepth > 0) angleDepth--;
                }

                if (c == delimiter && parenDepth == 0 && braceDepth == 0 && bracketDepth == 0 && angleDepth == 0)
                {
                    result.Add(text.Substring(start, i - start));
                    start = i + 1;
                }
            }

            if (start <= text.Length)
                result.Add(text.Substring(start));

            return result;
        }

        private static HashSet<int> FindMatchedAnglePositions(string text)
        {
            var matched = new HashSet<int>();
            var stack = new Stack<int>();
            int parenDepth = 0, braceDepth = 0, bracketDepth = 0;
            bool inString = false, inChar = false, inLine = false, inBlock = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                char prev = (i > 0) ? text[i - 1] : '\0';
                char next = (i + 1 < text.Length) ? text[i + 1] : '\0';

                if (inLine) { if (c == '\n') inLine = false; continue; }
                if (inBlock) { if (c == '*' && next == '/') { inBlock = false; i++; } continue; }
                if (inString) { if (c == '\\') i++; else if (c == '"') inString = false; continue; }
                if (inChar) { if (c == '\\') i++; else if (c == '\'') inChar = false; continue; }
                if (c == '/' && next == '/') { inLine = true; i++; continue; }
                if (c == '/' && next == '*') { inBlock = true; i++; continue; }
                if (c == 'R' && next == '"')
                {
                    int rawEnd = FindRawStringEnd(text, i);
                    if (rawEnd >= i) { i = rawEnd; continue; }
                }
                if (c == '"') { inString = true; continue; }
                if (c == '\'' && !IsDigitSeparator(text, i)) { inChar = true; continue; }

                if (c == '(') parenDepth++;
                else if (c == ')' && parenDepth > 0) parenDepth--;
                else if (c == '{') braceDepth++;
                else if (c == '}' && braceDepth > 0) braceDepth--;
                else if (c == '[') bracketDepth++;
                else if (c == ']' && bracketDepth > 0) bracketDepth--;
                else if (parenDepth == 0 && braceDepth == 0 && bracketDepth == 0)
                {
                    if (c == '<' && prev != '<' && next != '<' && next != '=')
                    {
                        stack.Push(i);
                    }
                    else if (c == '>' && prev != '-' && next != '=' && stack.Count > 0)
                    {
                        int openIdx = stack.Pop();
                        matched.Add(openIdx);
                        matched.Add(i);
                    }
                    else if (c == ';')
                    {
                        stack.Clear();
                    }
                }
            }
            return matched;
        }

        public static string ExtractLeadingBlockComment(string code)
        {
            if (string.IsNullOrEmpty(code)) return string.Empty;
            string trimmed = code.TrimStart();
            if (trimmed.StartsWith("/*"))
            {
                int end = trimmed.IndexOf("*/", 2, StringComparison.Ordinal);
                if (end > 0)
                    return trimmed.Substring(0, end + 2);
            }
            else if (trimmed.StartsWith("//"))
            {
                var sb = new StringBuilder();
                string[] lines = trimmed.Split('\n');
                foreach (var l in lines)
                {
                    string lt = l.TrimEnd('\r');
                    if (lt.TrimStart().StartsWith("//"))
                        sb.AppendLine(lt);
                    else
                        break;
                }
                return sb.ToString().TrimEnd();
            }
            return string.Empty;
        }

        public static string ExtractTrailingLineComment(string line, out string codePart)
        {
            codePart = line;
            if (string.IsNullOrEmpty(line)) return string.Empty;

            bool inString = false;
            bool inChar = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                char next = (i + 1 < line.Length) ? line[i + 1] : '\0';
                if (inString)
                {
                    if (c == '\\') i++;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (inChar)
                {
                    if (c == '\\') i++;
                    else if (c == '\'') inChar = false;
                    continue;
                }
                if (c == '"') { inString = true; continue; }
                if (c == '\'') { inChar = true; continue; }
                if (c == '/' && next == '/')
                {
                    codePart = line.Substring(0, i);
                    return line.Substring(i);
                }
            }
            return string.Empty;
        }

        private static readonly ConcurrentDictionary<string, Regex> CompiledRegexCache = new ConcurrentDictionary<string, Regex>(StringComparer.Ordinal);

        /// <summary>
        /// Replaces whole-word identifier occurrences outside string/char literals and comments.
        /// </summary>
        public static string ReplaceOutsideStringsAndComments(string code, string pattern, MatchEvaluator evaluator)
        {
            if (string.IsNullOrEmpty(code)) return code;

            var sb = new StringBuilder(code.Length + 32);
            var codeChunk = new StringBuilder();
            Regex regex = CompiledRegexCache.GetOrAdd(pattern, p => new Regex(p, RegexOptions.Compiled));

            bool inString = false;
            bool inChar = false;
            bool inLineComment = false;
            bool inBlockComment = false;

            Action flushChunk = () =>
            {
                if (codeChunk.Length > 0)
                {
                    sb.Append(regex.Replace(codeChunk.ToString(), evaluator));
                    codeChunk.Clear();
                }
            };

            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                char next = (i + 1 < code.Length) ? code[i + 1] : '\0';

                if (inLineComment)
                {
                    sb.Append(c);
                    if (c == '\n') inLineComment = false;
                    continue;
                }
                if (inBlockComment)
                {
                    sb.Append(c);
                    if (c == '*' && next == '/')
                    {
                        sb.Append(next);
                        i++;
                        inBlockComment = false;
                    }
                    continue;
                }
                if (inString)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < code.Length)
                    {
                        sb.Append(code[++i]);
                    }
                    else if (c == '"') inString = false;
                    continue;
                }
                if (inChar)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < code.Length)
                    {
                        sb.Append(code[++i]);
                    }
                    else if (c == '\'') inChar = false;
                    continue;
                }

                if (c == '/' && next == '/')
                {
                    flushChunk();
                    inLineComment = true;
                    sb.Append(c);
                    sb.Append(next);
                    i++;
                    continue;
                }
                if (c == '/' && next == '*')
                {
                    flushChunk();
                    inBlockComment = true;
                    sb.Append(c);
                    sb.Append(next);
                    i++;
                    continue;
                }
                if (c == 'R' && next == '"')
                {
                    int rawEnd = FindRawStringEnd(code, i);
                    if (rawEnd >= i)
                    {
                        flushChunk();
                        sb.Append(code, i, rawEnd - i + 1);
                        i = rawEnd;
                        continue;
                    }
                }
                if (c == '"')
                {
                    flushChunk();
                    inString = true;
                    sb.Append(c);
                    continue;
                }
                if (c == '\'' && !IsDigitSeparator(code, i))
                {
                    flushChunk();
                    inChar = true;
                    sb.Append(c);
                    continue;
                }

                codeChunk.Append(c);
            }

            flushChunk();
            return sb.ToString();
        }
    }
}
