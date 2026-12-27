using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FxStudio.Editor.Auditor {
    public enum CsTokenKind {
        Identifier = 0,
        Keyword = 1,
        StringLiteral = 2,
        NumberLiteral = 3,
        Symbol = 4,
        EndOfFile = 5
    }

    public enum CsTypeKind {
        Class = 0,
        Struct = 1,
        Record = 2,
        Enum = 3,
        Interface = 4
    }

    public enum CsAccessModifier {
        Default = 0,
        Public = 1,
        Internal = 2,
        Private = 3,
        Protected = 4,
        ProtectedInternal = 5,
        PrivateProtected = 6,
        File = 7
    }

    public readonly struct CsToken {
        public CsTokenKind Kind { get; }
        public string Text { get; }
        public string RawText { get; }
        public string StringValue { get; }
        public int Line { get; }
        public int Index { get; }

        public CsToken(CsTokenKind kind, string text, int line, int index)
            : this(kind, text, line, index, text, null) {
        }

        public CsToken(
            CsTokenKind kind,
            string text,
            int line,
            int index,
            string rawText,
            string stringValue) {
            Kind = kind;
            Text = text;
            RawText = rawText ?? text;
            StringValue = stringValue;
            Line = line;
            Index = index;
        }
    }

    public readonly struct UsingDirectiveInfo {
        public string Alias { get; }
        public string Target { get; }
        public bool IsStatic { get; }
        public int Line { get; }

        public UsingDirectiveInfo(string alias, string target, bool isStatic, int line) {
            Alias = alias;
            Target = target;
            IsStatic = isStatic;
            Line = line;
        }
    }

    public readonly struct TypeDeclInfo {
        public string Name { get; }
        public IReadOnlyList<string> BaseTypes { get; }
        public int Line { get; }
        public int OpenBraceTokenIndex { get; }
        public int CloseBraceTokenIndex { get; }
        public bool IsPartial { get; }
        public bool IsStatic { get; }
        public bool IsReadOnly { get; }
        public bool IsNested { get; }
        public CsTypeKind TypeKind { get; }
        public CsAccessModifier AccessModifier { get; }
        public bool HasMetaProperty { get; }
        public int MetaPropertyLine { get; }
        public IReadOnlyList<string> MethodNames { get; }

        public TypeDeclInfo(
            string name,
            IReadOnlyList<string> baseTypes,
            int line,
            int openBraceTokenIndex,
            int closeBraceTokenIndex)
            : this(
                name,
                baseTypes,
                line,
                openBraceTokenIndex,
                closeBraceTokenIndex,
                false,
                false,
                false,
                false,
                CsTypeKind.Class,
                CsAccessModifier.Default,
                false,
                0,
                Array.Empty<string>()) {
        }

        public TypeDeclInfo(
            string name,
            IReadOnlyList<string> baseTypes,
            int line,
            int openBraceTokenIndex,
            int closeBraceTokenIndex,
            bool isPartial,
            bool isStatic)
            : this(
                name,
                baseTypes,
                line,
                openBraceTokenIndex,
                closeBraceTokenIndex,
                isPartial,
                isStatic,
                false,
                false,
                CsTypeKind.Class,
                CsAccessModifier.Default,
                false,
                0,
                Array.Empty<string>()) {
        }

        public TypeDeclInfo(
            string name,
            IReadOnlyList<string> baseTypes,
            int line,
            int openBraceTokenIndex,
            int closeBraceTokenIndex,
            bool isPartial,
            bool isStatic,
            bool isReadOnly,
            bool isNested,
            CsTypeKind typeKind,
            CsAccessModifier accessModifier,
            bool hasMetaProperty,
            int metaPropertyLine,
            IReadOnlyList<string> methodNames) {
            Name = name;
            BaseTypes = baseTypes;
            Line = line;
            OpenBraceTokenIndex = openBraceTokenIndex;
            CloseBraceTokenIndex = closeBraceTokenIndex;
            IsPartial = isPartial;
            IsStatic = isStatic;
            IsReadOnly = isReadOnly;
            IsNested = isNested;
            TypeKind = typeKind;
            AccessModifier = accessModifier;
            HasMetaProperty = hasMetaProperty;
            MetaPropertyLine = metaPropertyLine;
            MethodNames = methodNames ?? Array.Empty<string>();
        }
    }

    public readonly struct ObjectCreationInfo {
        public string TypeName { get; }
        public int Line { get; }
        public List<ArgumentInfo> Arguments { get; }

        public ObjectCreationInfo(string typeName, int line, List<ArgumentInfo> arguments) {
            TypeName = typeName;
            Line = line;
            Arguments = arguments;
        }
    }

    public readonly struct ArgumentInfo {
        public string Name { get; }
        public string ExpressionText { get; }
        public int Line { get; }

        public ArgumentInfo(string name, string expressionText, int line) {
            Name = name;
            ExpressionText = expressionText;
            Line = line;
        }
    }

    public readonly struct MemberChainInfo {
        public string FullChain { get; }
        public string RootIdentifier { get; }
        public bool IsInvocation { get; }
        public int Line { get; }
        public int TokenIndex { get; }
        public string EnclosingTypeName { get; }

        public MemberChainInfo(string fullChain, string rootIdentifier, bool isInvocation, int line)
            : this(fullChain, rootIdentifier, isInvocation, line, -1, string.Empty) {
        }

        public MemberChainInfo(
            string fullChain,
            string rootIdentifier,
            bool isInvocation,
            int line,
            int tokenIndex,
            string enclosingTypeName) {
            FullChain = fullChain;
            RootIdentifier = rootIdentifier;
            IsInvocation = isInvocation;
            Line = line;
            TokenIndex = tokenIndex;
            EnclosingTypeName = enclosingTypeName ?? string.Empty;
        }
    }

    public readonly struct TypeRefInfo {
        public string TypeName { get; }
        public int Line { get; }

        public TypeRefInfo(string typeName, int line) {
            TypeName = typeName;
            Line = line;
        }
    }

    public readonly struct DeclaredValueIdentifierInfo {
        public string Identifier { get; }
        public string DeclaredType { get; }
        public int ScopeStartTokenIndex { get; }
        public int ScopeEndTokenIndex { get; }
        public string OwnerTypeName { get; }
        public bool IsTypeMember { get; }

        public DeclaredValueIdentifierInfo(
            string identifier,
            string declaredType,
            int scopeStartTokenIndex,
            int scopeEndTokenIndex,
            string ownerTypeName,
            bool isTypeMember) {
            Identifier = identifier;
            DeclaredType = declaredType ?? string.Empty;
            ScopeStartTokenIndex = scopeStartTokenIndex;
            ScopeEndTokenIndex = scopeEndTokenIndex;
            OwnerTypeName = ownerTypeName ?? string.Empty;
            IsTypeMember = isTypeMember;
        }
    }

    public sealed class ScannedCSharpSyntax {
        public List<UsingDirectiveInfo> Usings { get; } = new List<UsingDirectiveInfo>(8);
        public List<TypeDeclInfo> Types { get; } = new List<TypeDeclInfo>(2);
        public List<ObjectCreationInfo> ObjectCreations { get; } = new List<ObjectCreationInfo>(16);
        public List<MemberChainInfo> MemberChains { get; } = new List<MemberChainInfo>(64);
        public List<TypeRefInfo> TypeReferences { get; } = new List<TypeRefInfo>(32);
        public List<DeclaredValueIdentifierInfo> DeclaredValueIdentifiers { get; } = new List<DeclaredValueIdentifierInfo>(16);
        public List<string> MethodNames { get; } = new List<string>(8);
        public List<string> PropertyNames { get; } = new List<string>(8);
        public bool HasMetaProperty { get; set; }
        public int MetaPropertyLine { get; set; }
        public bool MetaReturnsDefault { get; set; }
    }

    public static partial class CSharpSyntaxScanner {
        private static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.Ordinal) {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
            "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
            "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
            "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
            "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
            "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this",
            "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort",
            "using", "virtual", "void", "volatile", "while", "var", "record", "init", "required",
            "dynamic", "nameof", "async", "nint", "nuint"
        };

        public static ScannedCSharpSyntax Scan(string source) {
            var result = new ScannedCSharpSyntax();
            if (string.IsNullOrEmpty(source)) {
                return result;
            }

            var interpolationHoles = new List<(string Code, int StartLine)>(8);
            var ppDirectives = new List<(int TokenIndex, string Directive)>(8);
            List<CsToken> tokens = TokenizeInternal(source, lineOffset: 0, interpolationHoles, ppDirectives);
            ParseSyntax(tokens, result, ppDirectives);

            for (int h = 0; h < interpolationHoles.Count; h++) {
                (string code, int startLine) = interpolationHoles[h];
                if (string.IsNullOrWhiteSpace(code)) {
                    continue;
                }

                var nestedHoles = new List<(string Code, int StartLine)>(4);
                var nestedPp = new List<(int TokenIndex, string Directive)>(2);
                List<CsToken> holeTokens = TokenizeInternal(code, startLine - 1, nestedHoles, nestedPp);
                if (holeTokens.Count > 1) {
                    ParseSyntax(holeTokens, result, nestedPp);
                }

                for (int nh = 0; nh < nestedHoles.Count; nh++) {
                    interpolationHoles.Add(nestedHoles[nh]);
                }
            }

            return result;
        }

        public static List<CsToken> Tokenize(string src) {
            return TokenizeInternal(src, lineOffset: 0, interpolationHoles: null, ppDirectives: null);
        }

        private static List<CsToken> TokenizeInternal(
            string src,
            int lineOffset,
            List<(string Code, int StartLine)> interpolationHoles,
            List<(int TokenIndex, string Directive)> ppDirectives) {
            var tokens = new List<CsToken>(Math.Max(64, src.Length / 6));
            int len = src.Length;
            int i = 0;
            int line = 1 + lineOffset;

            while (i < len) {
                char c = src[i];

                if (c == '\r') {
                    if (i + 1 < len && src[i + 1] == '\n') {
                        i++;
                    }

                    line++;
                    i++;
                    continue;
                }

                if (c == '\n') {
                    line++;
                    i++;
                    continue;
                }

                if (char.IsWhiteSpace(c)) {
                    i++;
                    continue;
                }

                if (c == '/' && i + 1 < len && src[i + 1] == '/') {
                    i += 2;
                    while (i < len && src[i] != '\n' && src[i] != '\r') {
                        i++;
                    }

                    continue;
                }

                if (c == '/' && i + 1 < len && src[i + 1] == '*') {
                    i += 2;
                    while (i < len) {
                        if (src[i] == '\n') {
                            line++;
                        } else if (src[i] == '*' && i + 1 < len && src[i + 1] == '/') {
                            i += 2;
                            break;
                        }

                        i++;
                    }

                    continue;
                }

                if (c == '#') {
                    int dirStart = i + 1;
                    while (i < len && src[i] != '\n' && src[i] != '\r') {
                        i++;
                    }

                    if (ppDirectives != null) {
                        string dirLine = src.Substring(dirStart, i - dirStart).TrimStart();
                        if (dirLine.StartsWith("if", StringComparison.Ordinal) &&
                            (dirLine.Length == 2 || char.IsWhiteSpace(dirLine[2]) || dirLine[2] == '(' || dirLine[2] == '!')) {
                            ppDirectives.Add((tokens.Count, "if"));
                        } else if (dirLine.StartsWith("elif", StringComparison.Ordinal) &&
                            (dirLine.Length == 4 || char.IsWhiteSpace(dirLine[4]) || dirLine[4] == '(' || dirLine[4] == '!')) {
                            ppDirectives.Add((tokens.Count, "elif"));
                        } else if (dirLine.StartsWith("else", StringComparison.Ordinal) &&
                            (dirLine.Length == 4 || char.IsWhiteSpace(dirLine[4]))) {
                            ppDirectives.Add((tokens.Count, "else"));
                        } else if (dirLine.StartsWith("endif", StringComparison.Ordinal) &&
                            (dirLine.Length == 5 || char.IsWhiteSpace(dirLine[5]))) {
                            ppDirectives.Add((tokens.Count, "endif"));
                        }
                    }

                    continue;
                }

                if (c == '"' || c == '$') {
                    int probe = i;
                    int dollarCount = 0;
                    while (probe < len && src[probe] == '$') {
                        dollarCount++;
                        probe++;
                    }

                    if (probe + 2 < len && src[probe] == '"' && src[probe + 1] == '"' && src[probe + 2] == '"') {
                        int startLine = line;
                        int tokenStart = i;
                        i = probe;
                        SkipRawStringLiteral(src, ref i, ref line, dollarCount, interpolationHoles);
                        string rawText = src.Substring(tokenStart, i - tokenStart);
                        string decoded = dollarCount == 0 ? UnwrapRawString(rawText) : null;
                        tokens.Add(new CsToken(CsTokenKind.StringLiteral, "\"\"", startLine, tokens.Count, rawText, decoded));
                        continue;
                    }
                }

                if ((c == '@' && i + 1 < len && src[i + 1] == '"') ||
                    (c == '$' && i + 1 < len && src[i + 1] == '"') ||
                    ((c == '$' || c == '@') && i + 2 < len && (src[i + 1] == '@' || src[i + 1] == '$') && src[i + 2] == '"')) {
                    bool isVerbatim = c == '@' || (i + 1 < len && src[i + 1] == '@');
                    bool isInterpolated = c == '$' || (i + 1 < len && src[i + 1] == '$');
                    int startLine = line;
                    int tokenStart = i;
                    int prefixLen = (isVerbatim && isInterpolated) ? 3 : 2;
                    i += prefixLen;
                    SkipStringBody(src, ref i, ref line, isVerbatim, isInterpolated, interpolationHoles);
                    string rawText = src.Substring(tokenStart, i - tokenStart);
                    string decoded = (!isInterpolated && isVerbatim)
                        ? UnescapeVerbatimString(rawText, prefixLen)
                        : null;
                    tokens.Add(new CsToken(CsTokenKind.StringLiteral, "\"\"", startLine, tokens.Count, rawText, decoded));
                    continue;
                }

                if (c == '"') {
                    int startLine = line;
                    int tokenStart = i;
                    i++;
                    SkipStringBody(src, ref i, ref line, isVerbatim: false, isInterpolated: false, interpolationHoles: null);
                    string rawText = src.Substring(tokenStart, i - tokenStart);
                    string decoded = UnescapeRegularString(rawText);
                    tokens.Add(new CsToken(CsTokenKind.StringLiteral, "\"\"", startLine, tokens.Count, rawText, decoded));
                    continue;
                }

                if (c == '\'') {
                    int startLine = line;
                    int tokenStart = i;
                    SkipCharLiteral(src, ref i);
                    string rawText = src.Substring(tokenStart, i - tokenStart);
                    tokens.Add(new CsToken(CsTokenKind.StringLiteral, "''", startLine, tokens.Count, rawText, null));
                    continue;
                }

                if (char.IsLetter(c) || c == '_' || c == '@') {
                    int start = i;
                    bool isVerbatimId = c == '@';
                    if (isVerbatimId) {
                        i++;
                    }

                    while (i < len && (char.IsLetterOrDigit(src[i]) || src[i] == '_')) {
                        i++;
                    }

                    string rawWord = src.Substring(start, i - start);
                    string word = isVerbatimId && rawWord.Length > 1 ? rawWord.Substring(1) : rawWord;
                    CsTokenKind kind = !isVerbatimId && Keywords.Contains(word)
                        ? CsTokenKind.Keyword
                        : CsTokenKind.Identifier;
                    tokens.Add(new CsToken(kind, word, line, tokens.Count, rawWord, null));
                    continue;
                }

                if (char.IsDigit(c)) {
                    int start = i;
                    while (i < len && (char.IsLetterOrDigit(src[i]) || src[i] == '.' || src[i] == '_')) {
                        if (src[i] == '.' && (i + 1 >= len || !char.IsDigit(src[i + 1]))) {
                            break;
                        }

                        i++;
                    }

                    tokens.Add(new CsToken(CsTokenKind.NumberLiteral, src.Substring(start, i - start), line, tokens.Count));
                    continue;
                }

                if (c == ':' && i + 1 < len && src[i + 1] == ':') {
                    tokens.Add(new CsToken(CsTokenKind.Symbol, "::", line, tokens.Count));
                    i += 2;
                    continue;
                }

                if (c == '=' && i + 1 < len && src[i + 1] == '>') {
                    tokens.Add(new CsToken(CsTokenKind.Symbol, "=>", line, tokens.Count));
                    i += 2;
                    continue;
                }

                tokens.Add(new CsToken(CsTokenKind.Symbol, c.ToString(), line, tokens.Count));
                i++;
            }

            tokens.Add(new CsToken(CsTokenKind.EndOfFile, string.Empty, line, tokens.Count));
            return tokens;
        }

        private static string UnescapeRegularString(string raw) {
            if (string.IsNullOrEmpty(raw) || raw.Length < 2 || raw[0] != '"' || raw[raw.Length - 1] != '"') {
                return null;
            }

            var sb = new StringBuilder(raw.Length - 2);
            int end = raw.Length - 1;
            for (int k = 1; k < end; k++) {
                char ch = raw[k];
                if (ch != '\\') {
                    sb.Append(ch);
                    continue;
                }

                if (k + 1 >= end) {
                    break;
                }

                char esc = raw[++k];
                switch (esc) {
                    case '\\':
                        sb.Append('\\');
                        break;
                    case '"':
                        sb.Append('"');
                        break;
                    case '\'':
                        sb.Append('\'');
                        break;
                    case 'n':
                        sb.Append('\n');
                        break;
                    case 'r':
                        sb.Append('\r');
                        break;
                    case 't':
                        sb.Append('\t');
                        break;
                    case '0':
                        sb.Append('\0');
                        break;
                    case 'a':
                        sb.Append('\a');
                        break;
                    case 'b':
                        sb.Append('\b');
                        break;
                    case 'f':
                        sb.Append('\f');
                        break;
                    case 'v':
                        sb.Append('\v');
                        break;
                    case 'u':
                        if (k + 4 < end && int.TryParse(raw.Substring(k + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int uVal)) {
                            sb.Append((char)uVal);
                            k += 4;
                        } else {
                            sb.Append(esc);
                        }

                        break;
                    default:
                        sb.Append(esc);
                        break;
                }
            }

            return sb.ToString();
        }

        private static string UnescapeVerbatimString(string raw, int prefixLen) {
            if (string.IsNullOrEmpty(raw) || raw.Length <= prefixLen || raw[raw.Length - 1] != '"') {
                return null;
            }

            string inner = raw.Substring(prefixLen, raw.Length - prefixLen - 1);
            return inner.Replace("\"\"", "\"");
        }

        private static string UnwrapRawString(string raw) {
            if (string.IsNullOrEmpty(raw)) {
                return null;
            }

            int leadQuotes = 0;
            while (leadQuotes < raw.Length && raw[leadQuotes] == '"') {
                leadQuotes++;
            }

            if (leadQuotes < 3 || raw.Length < leadQuotes * 2) {
                return null;
            }

            return raw.Substring(leadQuotes, raw.Length - leadQuotes * 2).Trim();
        }

        private static void SkipRawStringLiteral(
            string src,
            ref int i,
            ref int line,
            int dollarCount,
            List<(string Code, int StartLine)> interpolationHoles = null) {
            int len = src.Length;
            int quoteCount = 0;
            while (i < len && src[i] == '"') {
                quoteCount++;
                i++;
            }

            while (i < len) {
                char ch = src[i];
                if (ch == '\n') {
                    line++;
                    i++;
                    continue;
                }

                if (ch == '"') {
                    int run = 0;
                    while (i + run < len && src[i + run] == '"') {
                        run++;
                    }

                    i += run;
                    if (run >= quoteCount) {
                        return;
                    }

                    continue;
                }

                if (dollarCount > 0 && ch == '{') {
                    int openRun = 0;
                    while (i + openRun < len && src[i + openRun] == '{') {
                        openRun++;
                    }

                    i += openRun;
                    if (openRun >= dollarCount) {
                        int holeStart = i;
                        int holeStartLine = line;
                        int holeEnd = SkipRawInterpolationHole(src, ref i, ref line, dollarCount);
                        if (interpolationHoles != null && holeEnd > holeStart) {
                            interpolationHoles.Add((src.Substring(holeStart, holeEnd - holeStart), holeStartLine));
                        }
                    }

                    continue;
                }

                i++;
            }
        }

        private static int SkipRawInterpolationHole(string src, ref int i, ref int line, int dollarCount) {
            int len = src.Length;
            int braceDepth = 0;

            while (i < len) {
                char ch = src[i];
                if (ch == '\n') {
                    line++;
                    i++;
                    continue;
                }

                if (ch == '/' && i + 1 < len && src[i + 1] == '/') {
                    i += 2;
                    while (i < len && src[i] != '\n' && src[i] != '\r') {
                        i++;
                    }

                    continue;
                }

                if (ch == '/' && i + 1 < len && src[i + 1] == '*') {
                    i += 2;
                    while (i < len) {
                        if (src[i] == '\n') {
                            line++;
                        } else if (src[i] == '*' && i + 1 < len && src[i + 1] == '/') {
                            i += 2;
                            break;
                        }

                        i++;
                    }

                    continue;
                }

                if (ch == '"' || ch == '$') {
                    int probe = i;
                    int nestedDollars = 0;
                    while (probe < len && src[probe] == '$') {
                        nestedDollars++;
                        probe++;
                    }

                    if (probe + 2 < len && src[probe] == '"' && src[probe + 1] == '"' && src[probe + 2] == '"') {
                        i = probe;
                        SkipRawStringLiteral(src, ref i, ref line, nestedDollars);
                        continue;
                    }
                }

                if ((ch == '$' || ch == '@') && i + 2 < len && (src[i + 1] == '@' || src[i + 1] == '$') && src[i + 2] == '"') {
                    i += 3;
                    SkipStringBody(src, ref i, ref line, isVerbatim: true, isInterpolated: true);
                    continue;
                }

                if (ch == '@' && i + 1 < len && src[i + 1] == '"') {
                    i += 2;
                    SkipStringBody(src, ref i, ref line, isVerbatim: true, isInterpolated: false);
                    continue;
                }

                if (ch == '$' && i + 1 < len && src[i + 1] == '"') {
                    i += 2;
                    SkipStringBody(src, ref i, ref line, isVerbatim: false, isInterpolated: true);
                    continue;
                }

                if (ch == '"') {
                    i++;
                    SkipStringBody(src, ref i, ref line, isVerbatim: false, isInterpolated: false);
                    continue;
                }

                if (ch == '\'') {
                    SkipCharLiteral(src, ref i);
                    continue;
                }

                if (ch == '{') {
                    braceDepth++;
                    i++;
                    continue;
                }

                if (ch == '}') {
                    if (braceDepth > 0) {
                        braceDepth--;
                        i++;
                        continue;
                    }

                    int closeRun = 0;
                    while (i + closeRun < len && src[i + closeRun] == '}') {
                        closeRun++;
                    }

                    if (closeRun >= dollarCount) {
                        int holeEnd = i;
                        i += dollarCount;
                        return holeEnd;
                    }

                    i += closeRun;
                    continue;
                }

                i++;
            }

            return i;
        }

        private static void SkipCharLiteral(string src, ref int i) {
            int len = src.Length;
            i++;
            while (i < len) {
                if (src[i] == '\\') {
                    i += 2;
                    continue;
                }

                if (src[i] == '\'') {
                    i++;
                    return;
                }

                i++;
            }
        }

        private static void SkipStringBody(
            string src,
            ref int i,
            ref int line,
            bool isVerbatim,
            bool isInterpolated,
            List<(string Code, int StartLine)> interpolationHoles = null) {
            int len = src.Length;
            int interpolationDepth = 0;
            int holeStart = -1;
            int holeStartLine = line;

            while (i < len) {
                char ch = src[i];

                if (isInterpolated && interpolationDepth > 0) {
                    if (ch == '\n') {
                        line++;
                        i++;
                        continue;
                    }

                    if (ch == '/' && i + 1 < len && src[i + 1] == '/') {
                        i += 2;
                        while (i < len && src[i] != '\n' && src[i] != '\r') {
                            i++;
                        }

                        continue;
                    }

                    if (ch == '/' && i + 1 < len && src[i + 1] == '*') {
                        i += 2;
                        while (i < len) {
                            if (src[i] == '\n') {
                                line++;
                            } else if (src[i] == '*' && i + 1 < len && src[i + 1] == '/') {
                                i += 2;
                                break;
                            }

                            i++;
                        }

                        continue;
                    }

                    if (ch == '"' || ch == '$') {
                        int probe = i;
                        int nestedDollars = 0;
                        while (probe < len && src[probe] == '$') {
                            nestedDollars++;
                            probe++;
                        }

                        if (probe + 2 < len && src[probe] == '"' && src[probe + 1] == '"' && src[probe + 2] == '"') {
                            i = probe;
                            SkipRawStringLiteral(src, ref i, ref line, nestedDollars);
                            continue;
                        }
                    }

                    if ((ch == '$' || ch == '@') && i + 2 < len && (src[i + 1] == '@' || src[i + 1] == '$') && src[i + 2] == '"') {
                        i += 3;
                        SkipStringBody(src, ref i, ref line, isVerbatim: true, isInterpolated: true);
                        continue;
                    }

                    if (ch == '@' && i + 1 < len && src[i + 1] == '"') {
                        i += 2;
                        SkipStringBody(src, ref i, ref line, isVerbatim: true, isInterpolated: false);
                        continue;
                    }

                    if (ch == '$' && i + 1 < len && src[i + 1] == '"') {
                        i += 2;
                        SkipStringBody(src, ref i, ref line, isVerbatim: false, isInterpolated: true);
                        continue;
                    }

                    if (ch == '"') {
                        i++;
                        SkipStringBody(src, ref i, ref line, isVerbatim: false, isInterpolated: false);
                        continue;
                    }

                    if (ch == '\'') {
                        SkipCharLiteral(src, ref i);
                        continue;
                    }

                    if (ch == '{') {
                        interpolationDepth++;
                        i++;
                        continue;
                    }

                    if (ch == '}') {
                        interpolationDepth--;
                        if (interpolationDepth == 0 && interpolationHoles != null && holeStart >= 0 && i > holeStart) {
                            interpolationHoles.Add((src.Substring(holeStart, i - holeStart), holeStartLine));
                            holeStart = -1;
                        }

                        i++;
                        continue;
                    }

                    i++;
                    continue;
                }

                if (ch == '\n') {
                    line++;
                }

                if (isInterpolated && ch == '{') {
                    if (i + 1 < len && src[i + 1] == '{') {
                        i += 2;
                        continue;
                    }

                    interpolationDepth = 1;
                    i++;
                    holeStart = i;
                    holeStartLine = line;
                    continue;
                }

                if (isInterpolated && ch == '}' && i + 1 < len && src[i + 1] == '}') {
                    i += 2;
                    continue;
                }

                if (isVerbatim) {
                    if (ch == '"') {
                        if (i + 1 < len && src[i + 1] == '"') {
                            i += 2;
                            continue;
                        }

                        i++;
                        return;
                    }

                    i++;
                } else {
                    if (ch == '\\') {
                        i += 2;
                        continue;
                    }

                    if (ch == '"') {
                        i++;
                        return;
                    }

                    i++;
                }
            }
        }
    }
}
