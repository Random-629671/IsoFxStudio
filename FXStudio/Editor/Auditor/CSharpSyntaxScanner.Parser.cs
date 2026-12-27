using System;
using System.Collections.Generic;
using System.Text;

namespace FxStudio.Editor.Auditor {
    public static partial class CSharpSyntaxScanner {
        private static readonly HashSet<string> BuiltinTypeKeywords = new HashSet<string>(StringComparer.Ordinal) {
            "global", "int", "float", "double", "decimal", "bool", "string", "char",
            "byte", "sbyte", "short", "ushort", "uint", "long", "ulong", "object",
            "void", "dynamic", "nint", "nuint"
        };

        private static readonly HashSet<string> DeclarationModifiers = new HashSet<string>(StringComparer.Ordinal) {
            "public", "private", "protected", "internal", "static", "virtual", "override",
            "abstract", "sealed", "new", "extern", "unsafe", "async", "partial", "readonly", "ref"
        };

        private static readonly HashSet<string> NonMethodPrecedingTokens = new HashSet<string>(StringComparer.Ordinal) {
            ".", "::", "new", "return", "throw", "typeof", "nameof", "sizeof",
            "if", "while", "for", "foreach", "switch", "catch", "using", "lock",
            "fixed", "case", "(", "[", ",", "=", "+", "-", "*", "/", "%", "&", "|", "^", "!", "~", ":", "=>"
        };

        private static readonly HashSet<string> NonCastPrecedingKeywords = new HashSet<string>(StringComparer.Ordinal) {
            "if", "while", "for", "foreach", "switch", "catch", "using", "lock", "fixed", "sizeof", "typeof", "nameof"
        };

        private static readonly HashSet<string> CastOperandStartKeywords = new HashSet<string>(StringComparer.Ordinal) {
            "null", "true", "false", "this", "base", "new", "default", "typeof", "nameof", "checked", "unchecked", "switch"
        };

        private sealed class MutableTypeState {
            public string Name;
            public List<string> BaseTypes;
            public int Line;
            public int OpenBraceTokenIndex;
            public int CloseBraceTokenIndex;
            public bool IsPartial;
            public bool IsStatic;
            public bool IsReadOnly;
            public bool IsNested;
            public CsTypeKind TypeKind;
            public CsAccessModifier AccessModifier;
            public bool HasMetaProperty;
            public int MetaPropertyLine;
            public readonly List<string> MethodNames = new List<string>(8);
        }

        private static void ParseSyntax(
            List<CsToken> tokens,
            ScannedCSharpSyntax output,
            List<(int TokenIndex, string Directive)> ppDirectives = null) {
            int count = tokens.Count - 1;
            PrecomputeBrackets(tokens, count, out int[] matchingCloseBrace, out int[] matchingCloseParen);

            var braceStack = new Stack<(int TokenIndex, int TypeListIndex)>();
            var typeStates = new List<MutableTypeState>(4);
            var activeTypeStack = new List<int>(4);
            var ppBraceSnapshots = new Stack<(List<(int TokenIndex, int TypeListIndex)> Braces, List<int> ActiveTypes)>(4);
            int ppIdx = 0;

            for (int i = 0; i < count; i++) {
                while (ppDirectives != null && ppIdx < ppDirectives.Count && ppDirectives[ppIdx].TokenIndex <= i) {
                    string dir = ppDirectives[ppIdx].Directive;
                    ppIdx++;
                    if (dir == "if") {
                        ppBraceSnapshots.Push((
                            new List<(int, int)>(braceStack),
                            new List<int>(activeTypeStack)));
                    } else if ((dir == "elif" || dir == "else") && ppBraceSnapshots.Count > 0) {
                        var snap = ppBraceSnapshots.Peek();
                        braceStack.Clear();
                        for (int k = snap.Braces.Count - 1; k >= 0; k--) {
                            braceStack.Push(snap.Braces[k]);
                        }

                        activeTypeStack.Clear();
                        activeTypeStack.AddRange(snap.ActiveTypes);
                    } else if (dir == "endif" && ppBraceSnapshots.Count > 0) {
                        ppBraceSnapshots.Pop();
                    }
                }

                CsToken tok = tokens[i];

                if (tok.Kind == CsTokenKind.Symbol) {
                    if (tok.Text == "{") {
                        braceStack.Push((i, -1));
                    } else if (tok.Text == "}" && braceStack.Count > 0) {
                        (int openIdx, int typeIdx) = braceStack.Pop();
                        if (typeIdx >= 0 && typeIdx < typeStates.Count) {
                            typeStates[typeIdx].OpenBraceTokenIndex = openIdx;
                            typeStates[typeIdx].CloseBraceTokenIndex = i;
                            if (activeTypeStack.Count > 0 && activeTypeStack[activeTypeStack.Count - 1] == typeIdx) {
                                activeTypeStack.RemoveAt(activeTypeStack.Count - 1);
                            }
                        }
                    } else if (tok.Text == "(") {
                        TryRecordCastTypeReference(tokens, i, output);
                    }

                    continue;
                }

                if (tok.Kind == CsTokenKind.Keyword && tok.Text == "using") {
                    if (i + 1 < count && tokens[i + 1].Text != "(" && !IsUsingDeclaration(tokens, i, count)) {
                        i = ParseUsingDirective(tokens, i, output);
                        continue;
                    }
                }

                if (tok.Kind == CsTokenKind.Keyword &&
                    (tok.Text == "class" || tok.Text == "struct" || tok.Text == "record" ||
                     tok.Text == "enum" || tok.Text == "interface")) {
                    if (i > 0 && tokens[i - 1].Text == ":") {
                        continue;
                    }

                    int kwIdx = i;
                    int next = i + 1;
                    CsTypeKind typeKind = ParseTypeKind(tok.Text, tokens, ref next, count);

                    if (next < count && tokens[next].Kind == CsTokenKind.Identifier) {
                        ExtractTypeModifiers(
                            tokens,
                            kwIdx,
                            out bool isPartial,
                            out bool isStatic,
                            out bool isReadOnly,
                            out CsAccessModifier accessMod);

                        string typeName = tokens[next].Text;
                        int declLine = tokens[next].Line;
                        var baseTypes = new List<string>(4);
                        int scan = next + 1;

                        if (scan < count && tokens[scan].Text == "<") {
                            SkipBalancedAngles(tokens, ref scan, count);
                        }

                        if (scan < count && tokens[scan].Text == "(") {
                            scan = matchingCloseParen[scan] >= 0 ? matchingCloseParen[scan] + 1 : scan + 1;
                        }

                        while (scan < count && tokens[scan].Text != "{" && tokens[scan].Text != ";") {
                            if (tokens[scan].Text == ":") {
                                scan++;
                                while (scan < count && tokens[scan].Text != "{" && tokens[scan].Text != ";" && tokens[scan].Text != "where") {
                                    if (tokens[scan].Text == "(") {
                                        scan = matchingCloseParen[scan] >= 0 ? matchingCloseParen[scan] + 1 : scan + 1;
                                        continue;
                                    }

                                    if (TryReadQualifiedName(tokens, ref scan, out string baseName)) {
                                        baseTypes.Add(baseName);
                                        output.TypeReferences.Add(new TypeRefInfo(baseName, tokens[scan - 1].Line));
                                    } else {
                                        scan++;
                                    }
                                }

                                while (scan < count && tokens[scan].Text != "{" && tokens[scan].Text != ";") {
                                    scan++;
                                }

                                break;
                            }

                            scan++;
                        }

                        bool isNested = activeTypeStack.Count > 0;
                        int typeIdx = typeStates.Count;
                        typeStates.Add(new MutableTypeState {
                            Name = typeName,
                            BaseTypes = baseTypes,
                            Line = declLine,
                            OpenBraceTokenIndex = -1,
                            CloseBraceTokenIndex = -1,
                            IsPartial = isPartial,
                            IsStatic = isStatic,
                            IsReadOnly = isReadOnly,
                            IsNested = isNested,
                            TypeKind = typeKind,
                            AccessModifier = accessMod
                        });

                        if (scan < count && tokens[scan].Text == "{") {
                            braceStack.Push((scan, typeIdx));
                            activeTypeStack.Add(typeIdx);
                            i = scan;
                            continue;
                        }
                    }
                }

                int directMemberTypeIdx = braceStack.Count > 0 ? braceStack.Peek().TypeListIndex : -1;
                int currentTypeIdx = activeTypeStack.Count > 0 ? activeTypeStack[activeTypeStack.Count - 1] : -1;
                string enclosingTypeName = currentTypeIdx >= 0 ? typeStates[currentTypeIdx].Name : string.Empty;

                if (tok.Kind == CsTokenKind.Keyword && tok.Text == "new") {
                    int scan = i + 1;
                    if (scan < count && tokens[scan].Text == "(") {
                        List<ArgumentInfo> args = ParseCallArguments(tokens, scan, out _);
                        string inferredType = InferTargetTypedNewType(tokens, i, typeStates, currentTypeIdx);
                        if (!string.IsNullOrEmpty(inferredType)) {
                            output.TypeReferences.Add(new TypeRefInfo(inferredType, tok.Line));
                            output.ObjectCreations.Add(new ObjectCreationInfo(inferredType, tok.Line, args));
                        }

                        continue;
                    }

                    if (TryReadQualifiedName(tokens, ref scan, out string createdType)) {
                        output.TypeReferences.Add(new TypeRefInfo(createdType, tok.Line));
                        var args = new List<ArgumentInfo>();
                        if (scan < count && tokens[scan].Text == "(") {
                            args = ParseCallArguments(tokens, scan, out _);
                        }

                        output.ObjectCreations.Add(new ObjectCreationInfo(createdType, tok.Line, args));
                    }

                    continue;
                }

                if (tok.Kind == CsTokenKind.Keyword && tok.Text == "typeof" &&
                    i + 2 < count && tokens[i + 1].Text == "(") {
                    int scan = i + 2;
                    if (TryReadQualifiedName(tokens, ref scan, out string typeArg)) {
                        output.TypeReferences.Add(new TypeRefInfo(typeArg, tok.Line));
                    }

                    continue;
                }

                if (tok.Kind == CsTokenKind.Keyword && (tok.Text == "is" || tok.Text == "as")) {
                    int scan = i + 1;
                    if (tok.Text == "is" && scan < count &&
                        tokens[scan].Kind == CsTokenKind.Identifier &&
                        tokens[scan].Text == "not") {
                        scan++;
                    }

                    if (scan < count) {
                        CsToken nextTok = tokens[scan];
                        if (nextTok.Kind == CsTokenKind.Keyword &&
                            (nextTok.Text == "null" || nextTok.Text == "true" || nextTok.Text == "false")) {
                            i = scan;
                            continue;
                        }

                        if (nextTok.Kind == CsTokenKind.Keyword && nextTok.Text == "var") {
                            if (scan + 1 < count && tokens[scan + 1].Kind == CsTokenKind.Identifier) {
                                int blockEnd = GetEnclosingBraceClose(braceStack, matchingCloseBrace, count - 1);
                                output.DeclaredValueIdentifiers.Add(new DeclaredValueIdentifierInfo(
                                    tokens[scan + 1].Text,
                                    "var",
                                    scan + 1,
                                    blockEnd,
                                    enclosingTypeName,
                                    isTypeMember: false));
                            }

                            i = scan;
                            continue;
                        }

                        if (nextTok.Text != "{" && nextTok.Text != "(" &&
                            TryReadQualifiedName(tokens, ref scan, out string checkedType) &&
                            checkedType != "and" && checkedType != "or" && checkedType != "not") {
                            output.TypeReferences.Add(new TypeRefInfo(checkedType, tok.Line));
                            int varProbe = scan;
                            SkipOptionalArrayAndNullableOnTypeRef(tokens, ref varProbe, count);
                            if (varProbe < count && tokens[varProbe].Kind == CsTokenKind.Identifier &&
                                tokens[varProbe].Text != "and" && tokens[varProbe].Text != "or") {
                                int blockEnd = GetEnclosingBraceClose(braceStack, matchingCloseBrace, count - 1);
                                output.DeclaredValueIdentifiers.Add(new DeclaredValueIdentifierInfo(
                                    tokens[varProbe].Text,
                                    checkedType,
                                    varProbe,
                                    blockEnd,
                                    enclosingTypeName,
                                    isTypeMember: false));
                            }
                        }
                    }

                    continue;
                }

                if (tok.Kind == CsTokenKind.Keyword && tok.Text == "var") {
                    if (i + 1 < count && tokens[i + 1].Kind == CsTokenKind.Identifier) {
                        int scopeEnd = ComputeDeclarationScopeEnd(
                            tokens,
                            i,
                            i + 1,
                            braceStack,
                            matchingCloseBrace,
                            matchingCloseParen,
                            count,
                            isMember: directMemberTypeIdx >= 0);
                        output.DeclaredValueIdentifiers.Add(new DeclaredValueIdentifierInfo(
                            tokens[i + 1].Text,
                            "var",
                            i + 1,
                            scopeEnd,
                            enclosingTypeName,
                            isTypeMember: directMemberTypeIdx >= 0));
                    }

                    continue;
                }

                if (tok.Kind == CsTokenKind.Keyword && BuiltinTypeKeywords.Contains(tok.Text) && tok.Text != "global") {
                    int probe = i + 1;
                    SkipOptionalArrayAndNullableOnTypeRef(tokens, ref probe, count);
                    if (probe < count && tokens[probe].Kind == CsTokenKind.Identifier &&
                        (probe + 1 >= count || tokens[probe + 1].Text != "(")) {
                        int scopeEnd = ComputeDeclarationScopeEnd(
                            tokens,
                            i,
                            probe,
                            braceStack,
                            matchingCloseBrace,
                            matchingCloseParen,
                            count,
                            isMember: directMemberTypeIdx >= 0);
                        output.DeclaredValueIdentifiers.Add(new DeclaredValueIdentifierInfo(
                            tokens[probe].Text,
                            tok.Text,
                            probe,
                            scopeEnd,
                            enclosingTypeName,
                            isTypeMember: directMemberTypeIdx >= 0));
                    }

                    continue;
                }

                if (tok.Kind == CsTokenKind.Identifier || (tok.Kind == CsTokenKind.Keyword && tok.Text == "global")) {
                    if (i >= 1 && tokens[i - 1].Text != "." && tokens[i - 1].Text != "::" && tokens[i - 1].Text != "new") {
                        if (tok.Text == "Meta" &&
                            i + 1 < count &&
                            (tokens[i + 1].Text == "=>" || tokens[i + 1].Text == "{")) {
                            bool atValidMemberScope = directMemberTypeIdx >= 0 || currentTypeIdx < 0;
                            if (atValidMemberScope) {
                                output.PropertyNames.Add("Meta");
                                bool isDefaultReturn = CheckMetaReturnsDefault(tokens, i + 1, count, matchingCloseBrace);

                                if (directMemberTypeIdx >= 0) {
                                    MutableTypeState ownerState = typeStates[directMemberTypeIdx];
                                    ownerState.HasMetaProperty = true;
                                    if (ownerState.MetaPropertyLine == 0) {
                                        ownerState.MetaPropertyLine = tok.Line;
                                    }

                                    if (ownerState.TypeKind != CsTypeKind.Struct &&
                                        ownerState.TypeKind != CsTypeKind.Enum &&
                                        ownerState.TypeKind != CsTypeKind.Interface) {
                                        if (!output.HasMetaProperty || (!ownerState.IsNested && ownerState.BaseTypes.Count > 0)) {
                                            output.MetaPropertyLine = tok.Line;
                                        }

                                        output.HasMetaProperty = true;
                                        if (isDefaultReturn) {
                                            output.MetaReturnsDefault = true;
                                        }
                                    }
                                } else {
                                    output.HasMetaProperty = true;
                                    output.MetaPropertyLine = tok.Line;
                                    if (isDefaultReturn) {
                                        output.MetaReturnsDefault = true;
                                    }
                                }
                            }
                        }

                        if (i + 1 < count &&
                            tokens[i + 1].Text == "(" &&
                            IsLikelyMethodDeclaration(tokens, i, directMemberTypeIdx, matchingCloseParen)) {
                            output.MethodNames.Add(tok.Text);
                            if (directMemberTypeIdx >= 0) {
                                typeStates[directMemberTypeIdx].MethodNames.Add(tok.Text);
                            }
                        }

                        if (i + 1 < count && tokens[i + 1].Kind == CsTokenKind.Identifier) {
                            output.TypeReferences.Add(new TypeRefInfo(tok.Text, tok.Line));
                            if (i + 2 >= count || tokens[i + 2].Text != "(") {
                                int scopeEnd = ComputeDeclarationScopeEnd(
                                    tokens,
                                    i,
                                    i + 1,
                                    braceStack,
                                    matchingCloseBrace,
                                    matchingCloseParen,
                                    count,
                                    isMember: directMemberTypeIdx >= 0);
                                output.DeclaredValueIdentifiers.Add(new DeclaredValueIdentifierInfo(
                                    tokens[i + 1].Text,
                                    tok.Text,
                                    i + 1,
                                    scopeEnd,
                                    enclosingTypeName,
                                    isTypeMember: directMemberTypeIdx >= 0));
                            }
                        }
                    }

                    bool isFluentAfterCallOrIndexer =
                        i >= 2 &&
                        tokens[i - 1].Text == "." &&
                        (tokens[i - 2].Text == ")" || tokens[i - 2].Text == "]");

                    if (i == 0 || (tokens[i - 1].Text != "." && tokens[i - 1].Text != "::") || isFluentAfterCallOrIndexer) {
                        int scan = i;
                        if (TryReadQualifiedChainWithGenerics(tokens, ref scan, out string chain, out string rootId, out List<string> genericTypes)) {
                            for (int g = 0; g < genericTypes.Count; g++) {
                                output.TypeReferences.Add(new TypeRefInfo(genericTypes[g], tok.Line));
                            }

                            bool isInvocation = scan < count && tokens[scan].Text == "(";
                            if (chain.IndexOf('.') >= 0 || chain.IndexOf("::", StringComparison.Ordinal) >= 0 || isInvocation) {
                                output.MemberChains.Add(new MemberChainInfo(
                                    chain,
                                    rootId,
                                    isInvocation,
                                    tok.Line,
                                    i,
                                    enclosingTypeName));
                            }

                            int typeSuffixScan = scan;
                            bool isArrayOrNullableType = TryConsumeArrayOrNullableTypeSuffix(
                                tokens,
                                ref typeSuffixScan,
                                count);

                            if (isArrayOrNullableType) {
                                output.TypeReferences.Add(new TypeRefInfo(chain, tok.Line));
                                if (typeSuffixScan < count &&
                                    tokens[typeSuffixScan].Kind == CsTokenKind.Identifier &&
                                    (typeSuffixScan + 1 >= count || tokens[typeSuffixScan + 1].Text != "(")) {
                                    int scopeEnd = ComputeDeclarationScopeEnd(
                                        tokens,
                                        i,
                                        typeSuffixScan,
                                        braceStack,
                                        matchingCloseBrace,
                                        matchingCloseParen,
                                        count,
                                        isMember: directMemberTypeIdx >= 0);
                                    output.DeclaredValueIdentifiers.Add(new DeclaredValueIdentifierInfo(
                                        tokens[typeSuffixScan].Text,
                                        chain,
                                        typeSuffixScan,
                                        scopeEnd,
                                        enclosingTypeName,
                                        isTypeMember: directMemberTypeIdx >= 0));
                                }
                            } else if (scan < count &&
                                       tokens[scan].Kind == CsTokenKind.Identifier &&
                                       (chain.IndexOf('.') >= 0 || chain.IndexOf("::", StringComparison.Ordinal) >= 0)) {
                                output.TypeReferences.Add(new TypeRefInfo(chain, tok.Line));
                                if (scan + 1 >= count || tokens[scan + 1].Text != "(") {
                                    int scopeEnd = ComputeDeclarationScopeEnd(
                                        tokens,
                                        i,
                                        scan,
                                        braceStack,
                                        matchingCloseBrace,
                                        matchingCloseParen,
                                        count,
                                        isMember: directMemberTypeIdx >= 0);
                                    output.DeclaredValueIdentifiers.Add(new DeclaredValueIdentifierInfo(
                                        tokens[scan].Text,
                                        chain,
                                        scan,
                                        scopeEnd,
                                        enclosingTypeName,
                                        isTypeMember: directMemberTypeIdx >= 0));
                                }
                            }

                            i = scan - 1;
                        }
                    }
                }
            }

            for (int t = 0; t < typeStates.Count; t++) {
                MutableTypeState s = typeStates[t];
                output.Types.Add(new TypeDeclInfo(
                    s.Name,
                    s.BaseTypes,
                    s.Line,
                    s.OpenBraceTokenIndex,
                    s.CloseBraceTokenIndex,
                    s.IsPartial,
                    s.IsStatic,
                    s.IsReadOnly,
                    s.IsNested,
                    s.TypeKind,
                    s.AccessModifier,
                    s.HasMetaProperty,
                    s.MetaPropertyLine,
                    s.MethodNames));
            }
        }

        private static void PrecomputeBrackets(
            List<CsToken> tokens,
            int count,
            out int[] matchingCloseBrace,
            out int[] matchingCloseParen) {
            matchingCloseBrace = new int[tokens.Count];
            matchingCloseParen = new int[tokens.Count];
            for (int i = 0; i < tokens.Count; i++) {
                matchingCloseBrace[i] = -1;
                matchingCloseParen[i] = -1;
            }

            var braceStack = new Stack<int>(16);
            var parenStack = new Stack<int>(16);
            for (int i = 0; i < count; i++) {
                string text = tokens[i].Text;
                if (text == "{") {
                    braceStack.Push(i);
                } else if (text == "}" && braceStack.Count > 0) {
                    matchingCloseBrace[braceStack.Pop()] = i;
                } else if (text == "(") {
                    parenStack.Push(i);
                } else if (text == ")" && parenStack.Count > 0) {
                    matchingCloseParen[parenStack.Pop()] = i;
                }
            }
        }

        private static CsTypeKind ParseTypeKind(string keywordText, List<CsToken> tokens, ref int next, int count) {
            if (keywordText == "enum") {
                return CsTypeKind.Enum;
            }

            if (keywordText == "interface") {
                return CsTypeKind.Interface;
            }

            if (keywordText == "struct") {
                return CsTypeKind.Struct;
            }

            if (keywordText == "record") {
                if (next < count && tokens[next].Kind == CsTokenKind.Keyword && tokens[next].Text == "struct") {
                    next++;
                    return CsTypeKind.Struct;
                }

                if (next < count && tokens[next].Kind == CsTokenKind.Keyword && tokens[next].Text == "class") {
                    next++;
                }

                return CsTypeKind.Record;
            }

            return CsTypeKind.Class;
        }

        private static void ExtractTypeModifiers(
            List<CsToken> tokens,
            int kwIdx,
            out bool isPartial,
            out bool isStatic,
            out bool isReadOnly,
            out CsAccessModifier accessModifier) {
            isPartial = false;
            isStatic = false;
            isReadOnly = false;
            bool hasPublic = false;
            bool hasInternal = false;
            bool hasPrivate = false;
            bool hasProtected = false;
            bool hasFile = false;

            int lookback = kwIdx - 1;
            while (lookback >= 0 && lookback >= kwIdx - 8) {
                CsToken prevMod = tokens[lookback];
                if (prevMod.Text == "{" || prevMod.Text == "}" || prevMod.Text == ";" || prevMod.Text == "]") {
                    break;
                }

                switch (prevMod.Text) {
                    case "partial":
                        isPartial = true;
                        break;
                    case "static":
                        isStatic = true;
                        break;
                    case "readonly":
                        isReadOnly = true;
                        break;
                    case "public":
                        hasPublic = true;
                        break;
                    case "internal":
                        hasInternal = true;
                        break;
                    case "private":
                        hasPrivate = true;
                        break;
                    case "protected":
                        hasProtected = true;
                        break;
                    case "file":
                        hasFile = true;
                        break;
                }

                lookback--;
            }

            if (hasPublic) {
                accessModifier = CsAccessModifier.Public;
            } else if (hasProtected && hasInternal) {
                accessModifier = CsAccessModifier.ProtectedInternal;
            } else if (hasPrivate && hasProtected) {
                accessModifier = CsAccessModifier.PrivateProtected;
            } else if (hasProtected) {
                accessModifier = CsAccessModifier.Protected;
            } else if (hasInternal) {
                accessModifier = CsAccessModifier.Internal;
            } else if (hasPrivate) {
                accessModifier = CsAccessModifier.Private;
            } else if (hasFile) {
                accessModifier = CsAccessModifier.File;
            } else {
                accessModifier = CsAccessModifier.Default;
            }
        }

        private static void SkipBalancedAngles(List<CsToken> tokens, ref int index, int count) {
            if (index >= count || tokens[index].Text != "<") {
                return;
            }

            int depth = 1;
            index++;
            while (index < count && depth > 0) {
                if (tokens[index].Text == "<") {
                    depth++;
                } else if (tokens[index].Text == ">") {
                    depth--;
                }

                index++;
            }
        }

        private static bool TryConsumeArrayRankSpecifier(List<CsToken> tokens, ref int index, int count) {
            if (index >= count || tokens[index].Text != "[") {
                return false;
            }

            int probe = index + 1;
            while (probe < count && tokens[probe].Text == ",") {
                probe++;
            }

            if (probe < count && tokens[probe].Text == "]") {
                index = probe + 1;
                return true;
            }

            return false;
        }

        private static bool HasTernaryColonAhead(List<CsToken> tokens, int startIdx, int count) {
            int depth = 0;
            int limit = Math.Min(count, startIdx + 32);
            for (int k = startIdx; k < limit; k++) {
                string t = tokens[k].Text;
                if (t == "(" || t == "[" || t == "{") {
                    depth++;
                    continue;
                }

                if (t == ")" || t == "]" || t == "}") {
                    if (depth == 0) {
                        return false;
                    }

                    depth--;
                    continue;
                }

                if (depth == 0) {
                    if (t == ":") {
                        return true;
                    }

                    if (t == ";" || t == "=" || t == "," || t == "=>") {
                        return false;
                    }
                }
            }

            return false;
        }

        private static bool TryConsumeArrayOrNullableTypeSuffix(
            List<CsToken> tokens,
            ref int scan,
            int count) {
            int probe = scan;
            bool sawArray = false;
            bool sawNullable = false;
            bool precededByCase = scan >= 2 && tokens[scan - 2].Text == "case";

            while (probe < count) {
                if (tokens[probe].Text == "?") {
                    if (probe + 1 < count && tokens[probe + 1].Text == ".") {
                        break;
                    }

                    if (probe + 1 < count && tokens[probe + 1].Text == "[") {
                        int tmp = probe + 1;
                        if (!TryConsumeArrayRankSpecifier(tokens, ref tmp, count)) {
                            break;
                        }

                        sawNullable = true;
                        sawArray = true;
                        probe = tmp;
                        continue;
                    }

                    if (probe + 1 < count &&
                        tokens[probe + 1].Kind == CsTokenKind.Identifier &&
                        (precededByCase || !HasTernaryColonAhead(tokens, probe + 1, count))) {
                        sawNullable = true;
                        probe++;
                        continue;
                    }

                    break;
                }

                if (tokens[probe].Text == "[") {
                    int tmp = probe;
                    if (TryConsumeArrayRankSpecifier(tokens, ref tmp, count)) {
                        sawArray = true;
                        probe = tmp;
                        continue;
                    }

                    break;
                }

                break;
            }

            if (sawArray || (sawNullable && probe < count && tokens[probe].Kind == CsTokenKind.Identifier)) {
                scan = probe;
                return true;
            }

            return false;
        }

        private static void SkipOptionalArrayAndNullableOnTypeRef(List<CsToken> tokens, ref int probe, int count) {
            while (probe < count) {
                if (tokens[probe].Text == "?") {
                    if (probe + 1 < count && tokens[probe + 1].Text == ".") {
                        break;
                    }

                    probe++;
                    continue;
                }

                if (tokens[probe].Text == "[") {
                    int tmp = probe;
                    if (TryConsumeArrayRankSpecifier(tokens, ref tmp, count)) {
                        probe = tmp;
                        continue;
                    }
                }

                break;
            }
        }

        private static int GetEnclosingBraceClose(
            Stack<(int TokenIndex, int TypeListIndex)> braceStack,
            int[] matchingCloseBrace,
            int fallbackEnd) {
            if (braceStack.Count == 0) {
                return fallbackEnd;
            }

            int openIdx = braceStack.Peek().TokenIndex;
            if (openIdx >= 0 && openIdx < matchingCloseBrace.Length && matchingCloseBrace[openIdx] >= 0) {
                return matchingCloseBrace[openIdx];
            }

            return fallbackEnd;
        }

        private static int ComputeDeclarationScopeEnd(
            List<CsToken> tokens,
            int typeStartIdx,
            int identifierIdx,
            Stack<(int TokenIndex, int TypeListIndex)> braceStack,
            int[] matchingCloseBrace,
            int[] matchingCloseParen,
            int count,
            bool isMember) {
            int braceClose = GetEnclosingBraceClose(braceStack, matchingCloseBrace, count - 1);
            if (isMember) {
                return braceClose;
            }

            int searchBack = Math.Max(0, typeStartIdx - 24);
            int openParen = -1;
            int depth = 0;
            for (int k = typeStartIdx - 1; k >= searchBack; k--) {
                string t = tokens[k].Text;
                if (t == ")") {
                    depth++;
                } else if (t == "(") {
                    if (depth == 0) {
                        openParen = k;
                        break;
                    }

                    depth--;
                } else if (t == "{" || t == "}" || t == ";") {
                    break;
                }
            }

            if (openParen >= 0 && openParen < matchingCloseParen.Length && matchingCloseParen[openParen] >= 0) {
                int closeParen = matchingCloseParen[openParen];
                if (closeParen + 1 < count) {
                    if (tokens[closeParen + 1].Text == "{" &&
                        matchingCloseBrace[closeParen + 1] >= 0) {
                        return matchingCloseBrace[closeParen + 1];
                    }

                    if (tokens[closeParen + 1].Text == "=>") {
                        int semi = closeParen + 2;
                        while (semi < count && tokens[semi].Text != ";" && tokens[semi].Text != "}") {
                            semi++;
                        }

                        return semi;
                    }
                }
            }

            return Math.Max(identifierIdx, braceClose);
        }

        private static bool CheckMetaReturnsDefault(
            List<CsToken> tokens,
            int bodyStartIdx,
            int count,
            int[] matchingCloseBrace) {
            if (bodyStartIdx >= count) {
                return false;
            }

            if (tokens[bodyStartIdx].Text == "=>") {
                return IsDefaultExpressionAt(tokens, bodyStartIdx + 1, count);
            }

            if (tokens[bodyStartIdx].Text == "{") {
                int closeIdx = bodyStartIdx < matchingCloseBrace.Length && matchingCloseBrace[bodyStartIdx] >= 0
                    ? matchingCloseBrace[bodyStartIdx]
                    : count - 1;
                for (int k = bodyStartIdx + 1; k < closeIdx; k++) {
                    if (tokens[k].Text == "get" && k + 1 < closeIdx && tokens[k + 1].Text == "=>") {
                        return IsDefaultExpressionAt(tokens, k + 2, closeIdx);
                    }

                    if (tokens[k].Text == "return" && k + 1 < closeIdx) {
                        return IsDefaultExpressionAt(tokens, k + 1, closeIdx);
                    }
                }
            }

            return false;
        }

        private static bool IsDefaultExpressionAt(List<CsToken> tokens, int exprIdx, int limit) {
            if (exprIdx >= limit || tokens[exprIdx].Text != "default") {
                return false;
            }

            if (exprIdx + 1 < limit && tokens[exprIdx + 1].Text == ";") {
                return true;
            }

            if (exprIdx + 1 < limit && tokens[exprIdx + 1].Text == "(") {
                int k = exprIdx + 2;
                while (k < limit && tokens[k].Text != ")") {
                    k++;
                }

                return k + 1 < limit && tokens[k + 1].Text == ";";
            }

            return false;
        }

        private static string InferTargetTypedNewType(
            List<CsToken> tokens,
            int newIdx,
            List<MutableTypeState> typeStates,
            int currentTypeIdx) {
            if (newIdx <= 1) {
                return string.Empty;
            }

            int prevIdx = newIdx - 1;
            string prevText = tokens[prevIdx].Text;

            if (prevText == "=>") {
                int k = prevIdx - 1;
                if (k >= 0 && tokens[k].Text == "Meta") {
                    return "FxMeta";
                }

                if (k >= 0 && tokens[k].Text == "get") {
                    int scan = k - 1;
                    while (scan >= 0 && tokens[scan].Text != "{" && tokens[scan].Text != ";") {
                        scan--;
                    }

                    if (scan > 0 && tokens[scan].Text == "{" && tokens[scan - 1].Text == "Meta") {
                        return "FxMeta";
                    }
                }

                if (k >= 0 && tokens[k].Text == ")") {
                    int pDepth = 1;
                    k--;
                    while (k >= 0 && pDepth > 0) {
                        if (tokens[k].Text == ")") pDepth++;
                        else if (tokens[k].Text == "(") pDepth--;
                        k--;
                    }

                    if (k >= 1 && TryReadBackwardTypeName(tokens, k - 1, out string retType)) {
                        return retType;
                    }
                }

                return string.Empty;
            }

            if (prevText == "=") {
                int nameIdx = prevIdx - 1;
                if (nameIdx >= 1 && tokens[nameIdx].Kind == CsTokenKind.Identifier) {
                    if (TryReadBackwardTypeName(tokens, nameIdx - 1, out string varType) && varType != "var") {
                        return varType;
                    }
                }

                return string.Empty;
            }

            if (prevText == "return") {
                int limit = currentTypeIdx >= 0 && typeStates[currentTypeIdx].OpenBraceTokenIndex >= 0
                    ? typeStates[currentTypeIdx].OpenBraceTokenIndex
                    : 0;
                int bDepth = 0;
                for (int k = prevIdx - 1; k > limit; k--) {
                    string t = tokens[k].Text;
                    if (t == "}") {
                        bDepth++;
                        continue;
                    }

                    if (t == "{") {
                        if (bDepth > 0) {
                            bDepth--;
                            continue;
                        }

                        if (k > 0 && tokens[k - 1].Text == "get") {
                            int scan = k - 2;
                            while (scan > limit && tokens[scan].Text != "{" && tokens[scan].Text != ";") {
                                scan--;
                            }

                            if (scan > limit && tokens[scan].Text == "{" && tokens[scan - 1].Text == "Meta") {
                                return "FxMeta";
                            }
                        }

                        if (k > 0 && tokens[k - 1].Text == "Meta") {
                            return "FxMeta";
                        }

                        if (k > 0 && tokens[k - 1].Text == ")") {
                            int mParen = k - 2;
                            int pDepth = 1;
                            while (mParen > limit && pDepth > 0) {
                                if (tokens[mParen].Text == ")") pDepth++;
                                else if (tokens[mParen].Text == "(") pDepth--;
                                mParen--;
                            }

                            if (mParen >= 1 && tokens[mParen].Kind == CsTokenKind.Identifier &&
                                TryReadBackwardTypeName(tokens, mParen - 1, out string mRetType)) {
                                return mRetType;
                            }
                        }

                        break;
                    }
                }
            }

            return string.Empty;
        }

        private static bool TryReadBackwardTypeName(List<CsToken> tokens, int typeEndIdx, out string typeName) {
            typeName = string.Empty;
            if (typeEndIdx < 0) {
                return false;
            }

            int p = typeEndIdx;
            if (tokens[p].Text == "?") {
                p--;
            }

            while (p >= 0 && tokens[p].Text == "]") {
                int scan = p - 1;
                while (scan >= 0 && tokens[scan].Text == ",") {
                    scan--;
                }

                if (scan < 0 || tokens[scan].Text != "[") {
                    return false;
                }

                p = scan - 1;
            }

            if (p < 0) {
                return false;
            }

            if (tokens[p].Text == ">") {
                int depth = 1;
                p--;
                while (p >= 0 && depth > 0) {
                    if (tokens[p].Text == ">") depth++;
                    else if (tokens[p].Text == "<") depth--;
                    p--;
                }

                if (depth != 0 || p < 0) {
                    return false;
                }
            }

            if (tokens[p].Kind != CsTokenKind.Identifier &&
                !(tokens[p].Kind == CsTokenKind.Keyword && BuiltinTypeKeywords.Contains(tokens[p].Text))) {
                return false;
            }

            var parts = new List<string>(4);
            while (p >= 0) {
                CsToken t = tokens[p];
                if (t.Kind == CsTokenKind.Identifier ||
                    (t.Kind == CsTokenKind.Keyword && BuiltinTypeKeywords.Contains(t.Text))) {
                    parts.Add(t.Text);
                    p--;
                    if (p >= 0 && (tokens[p].Text == "." || tokens[p].Text == "::")) {
                        parts.Add(tokens[p].Text);
                        p--;
                        if (p >= 0 && tokens[p].Text == ">") {
                            int gDepth = 1;
                            p--;
                            while (p >= 0 && gDepth > 0) {
                                if (tokens[p].Text == ">") gDepth++;
                                else if (tokens[p].Text == "<") gDepth--;
                                p--;
                            }
                        }

                        continue;
                    }
                }

                break;
            }

            if (parts.Count == 0) {
                return false;
            }

            parts.Reverse();
            typeName = string.Concat(parts);
            return true;
        }

        private static void TryRecordCastTypeReference(List<CsToken> tokens, int openParenIdx, ScannedCSharpSyntax output) {
            int count = tokens.Count - 1;
            if (openParenIdx > 0) {
                CsToken prev = tokens[openParenIdx - 1];
                if (prev.Kind == CsTokenKind.Keyword && NonCastPrecedingKeywords.Contains(prev.Text)) {
                    return;
                }
            }

            int scan = openParenIdx + 1;
            if (scan >= count) {
                return;
            }

            if (!TryReadQualifiedChainWithGenerics(tokens, ref scan, out string typeName, out _, out List<string> genericTypes)) {
                return;
            }

            while (scan + 1 < count && tokens[scan].Text == "[" && tokens[scan + 1].Text == "]") {
                scan += 2;
            }

            if (scan < count && tokens[scan].Text == "?") {
                scan++;
            }

            if (scan >= count || tokens[scan].Text != ")") {
                return;
            }

            int operandIdx = scan + 1;
            if (operandIdx >= count) {
                return;
            }

            CsToken next = tokens[operandIdx];
            bool startsCastOperand =
                next.Kind == CsTokenKind.Identifier ||
                next.Kind == CsTokenKind.NumberLiteral ||
                next.Kind == CsTokenKind.StringLiteral ||
                next.Text == "(" ||
                (next.Kind == CsTokenKind.Keyword && CastOperandStartKeywords.Contains(next.Text));

            if (!startsCastOperand) {
                return;
            }

            int line = tokens[openParenIdx].Line;
            output.TypeReferences.Add(new TypeRefInfo(typeName, line));
            for (int g = 0; g < genericTypes.Count; g++) {
                output.TypeReferences.Add(new TypeRefInfo(genericTypes[g], line));
            }
        }

        private static bool IsUsingDeclaration(List<CsToken> tokens, int usingIdx, int count) {
            int next = usingIdx + 1;
            if (next >= count) {
                return false;
            }

            string first = tokens[next].Text;
            if (first == "var" || first == "await") {
                return true;
            }

            if (first == "static") {
                return false;
            }

            // Using alias directive has form: using Alias = Target;
            if (next + 1 < count && tokens[next].Kind == CsTokenKind.Identifier && tokens[next + 1].Text == "=") {
                return false;
            }

            // Using declaration has form: using TypeName localName = expr;
            int scan = next;
            if (TryReadQualifiedName(tokens, ref scan, out _)) {
                SkipOptionalArrayAndNullableOnTypeRef(tokens, ref scan, count);
                if (scan + 1 < count && tokens[scan].Kind == CsTokenKind.Identifier && tokens[scan + 1].Text == "=") {
                    return true;
                }
            }

            return false;
        }

        private static int ParseUsingDirective(List<CsToken> tokens, int usingIdx, ScannedCSharpSyntax output) {
            int count = tokens.Count - 1;
            int line = tokens[usingIdx].Line;
            int scan = usingIdx + 1;
            bool isStatic = false;
            string alias = string.Empty;

            if (scan < count && tokens[scan].Kind == CsTokenKind.Keyword && tokens[scan].Text == "static") {
                isStatic = true;
                scan++;
            }

            if (scan + 1 < count && tokens[scan].Kind == CsTokenKind.Identifier && tokens[scan + 1].Text == "=") {
                alias = tokens[scan].Text;
                scan += 2;
            }

            if (TryReadQualifiedName(tokens, ref scan, out string target)) {
                output.Usings.Add(new UsingDirectiveInfo(alias, target, isStatic, line));
            }

            while (scan < count && tokens[scan].Text != ";") {
                scan++;
            }

            return scan;
        }

        private static bool IsLikelyMethodDeclaration(
            List<CsToken> tokens,
            int nameIdx,
            int directMemberTypeIdx,
            int[] matchingCloseParen) {
            if (nameIdx <= 0) {
                return false;
            }

            CsToken prev = tokens[nameIdx - 1];
            if (NonMethodPrecedingTokens.Contains(prev.Text)) {
                return false;
            }

            int p = nameIdx - 1;
            if (tokens[p].Text == "?") {
                p--;
            }

            while (p >= 0 && tokens[p].Text == "]") {
                int scan = p - 1;
                while (scan >= 0 && tokens[scan].Text == ",") {
                    scan--;
                }

                if (scan < 0 || tokens[scan].Text != "[") {
                    return false;
                }

                p = scan - 1;
                if (p >= 0 && tokens[p].Text == "?") {
                    p--;
                }
            }

            if (p < 0) {
                return false;
            }

            int typeStartIdx;
            if (tokens[p].Text == ")") {
                int depth = 1;
                bool sawCommaAtDepth1 = false;
                p--;
                while (p >= 0 && depth > 0) {
                    string t = tokens[p].Text;
                    if (t == ")") {
                        depth++;
                    } else if (t == "(") {
                        depth--;
                        if (depth == 0) {
                            break;
                        }
                    } else if (t == "," && depth == 1) {
                        sawCommaAtDepth1 = true;
                    }

                    p--;
                }

                if (depth != 0 || !sawCommaAtDepth1) {
                    return false;
                }

                typeStartIdx = p;
            } else {
                if (tokens[p].Text == ">") {
                    int gDepth = 1;
                    p--;
                    while (p >= 0 && gDepth > 0) {
                        if (tokens[p].Text == ">") gDepth++;
                        else if (tokens[p].Text == "<") gDepth--;
                        p--;
                    }

                    if (gDepth != 0 || p < 0) {
                        return false;
                    }
                }

                if (tokens[p].Kind == CsTokenKind.Keyword) {
                    if (!BuiltinTypeKeywords.Contains(tokens[p].Text)) {
                        return false;
                    }

                    typeStartIdx = p;
                } else if (tokens[p].Kind == CsTokenKind.Identifier) {
                    typeStartIdx = p;
                    while (typeStartIdx >= 2 &&
                           (tokens[typeStartIdx - 1].Text == "." || tokens[typeStartIdx - 1].Text == "::")) {
                        int beforeDot = typeStartIdx - 2;
                        if (tokens[beforeDot].Text == ">") {
                            int gDepth = 1;
                            beforeDot--;
                            while (beforeDot >= 0 && gDepth > 0) {
                                if (tokens[beforeDot].Text == ">") gDepth++;
                                else if (tokens[beforeDot].Text == "<") gDepth--;
                                beforeDot--;
                            }
                        }

                        if (beforeDot >= 0 &&
                            (tokens[beforeDot].Kind == CsTokenKind.Identifier ||
                             (tokens[beforeDot].Kind == CsTokenKind.Keyword && tokens[beforeDot].Text == "global"))) {
                            typeStartIdx = beforeDot;
                        } else {
                            break;
                        }
                    }
                } else {
                    return false;
                }
            }

            int beforeType = typeStartIdx - 1;
            if (beforeType >= 0 && DeclarationModifiers.Contains(tokens[beforeType].Text)) {
                return true;
            }

            if (directMemberTypeIdx >= 0 &&
                nameIdx + 1 < matchingCloseParen.Length &&
                matchingCloseParen[nameIdx + 1] >= 0) {
                int afterParams = matchingCloseParen[nameIdx + 1] + 1;
                if (afterParams < tokens.Count - 1) {
                    string nextTok = tokens[afterParams].Text;
                    return nextTok == "{" || nextTok == "=>" || nextTok == ";" || nextTok == "where";
                }
            }

            return false;
        }

        private static bool TryReadQualifiedName(List<CsToken> tokens, ref int index, out string name) {
            int count = tokens.Count - 1;
            int start = index;
            var sb = new StringBuilder();

            while (index < count) {
                CsToken cur = tokens[index];
                if (cur.Kind == CsTokenKind.Identifier || (cur.Kind == CsTokenKind.Keyword && cur.Text == "global")) {
                    sb.Append(cur.Text);
                    index++;

                    if (index < count && (tokens[index].Text == "." || tokens[index].Text == "::")) {
                        sb.Append(tokens[index].Text);
                        index++;
                        continue;
                    }

                    if (index < count && tokens[index].Text == "<") {
                        int depth = 1;
                        index++;
                        while (index < count && depth > 0) {
                            if (tokens[index].Text == "<") {
                                depth++;
                            } else if (tokens[index].Text == ">") {
                                depth--;
                            }

                            index++;
                        }
                    }

                    break;
                }

                index = start;
                name = string.Empty;
                return false;
            }

            name = sb.ToString();
            return name.Length > 0;
        }

        private static bool TryReadQualifiedChainWithGenerics(
            List<CsToken> tokens,
            ref int index,
            out string chain,
            out string rootIdentifier,
            out List<string> genericTypeArgs) {
            int count = tokens.Count - 1;
            var sb = new StringBuilder();
            genericTypeArgs = new List<string>(2);
            rootIdentifier = string.Empty;

            while (index < count) {
                CsToken cur = tokens[index];
                if (cur.Kind != CsTokenKind.Identifier && !(cur.Kind == CsTokenKind.Keyword && cur.Text == "global")) {
                    break;
                }

                if (rootIdentifier.Length == 0) {
                    rootIdentifier = cur.Text;
                }

                sb.Append(cur.Text);
                index++;

                if (index < count && tokens[index].Text == "<" && IsLikelyGenericTypeArgumentList(tokens, index, out int closingGtIndex)) {
                    ExtractGenericTypeReferences(tokens, index + 1, closingGtIndex, genericTypeArgs);
                    index = closingGtIndex + 1;
                }

                if (index < count && (tokens[index].Text == "." || tokens[index].Text == "::")) {
                    sb.Append(tokens[index].Text);
                    index++;
                    continue;
                }

                if (index + 1 < count && tokens[index].Text == "?" && tokens[index + 1].Text == ".") {
                    sb.Append('.');
                    index += 2;
                    continue;
                }

                break;
            }

            chain = sb.ToString();
            return chain.Length > 0;
        }

        private static void ExtractGenericTypeReferences(
            List<CsToken> tokens,
            int startIdx,
            int endExclusiveIdx,
            List<string> outputTypeArgs) {
            int k = startIdx;
            while (k < endExclusiveIdx) {
                CsToken tok = tokens[k];
                if (tok.Kind == CsTokenKind.Identifier || (tok.Kind == CsTokenKind.Keyword && tok.Text == "global")) {
                    var sb = new StringBuilder();
                    while (k < endExclusiveIdx) {
                        CsToken part = tokens[k];
                        if (part.Kind != CsTokenKind.Identifier && !(part.Kind == CsTokenKind.Keyword && part.Text == "global")) {
                            break;
                        }

                        sb.Append(part.Text);
                        k++;

                        if (k < endExclusiveIdx && (tokens[k].Text == "." || tokens[k].Text == "::")) {
                            sb.Append(tokens[k].Text);
                            k++;
                            continue;
                        }

                        break;
                    }

                    if (sb.Length > 0) {
                        outputTypeArgs.Add(sb.ToString());
                    }

                    continue;
                }

                k++;
            }
        }

        private static bool IsLikelyGenericTypeArgumentList(List<CsToken> tokens, int ltIndex, out int closingGtIndex) {
            int count = tokens.Count - 1;
            int depth = 1;
            closingGtIndex = -1;
            int limit = Math.Min(count, ltIndex + 64);

            for (int j = ltIndex + 1; j < limit; j++) {
                CsToken tok = tokens[j];
                string t = tok.Text;

                if (t == "<") {
                    depth++;
                    continue;
                }

                if (t == ">") {
                    depth--;
                    if (depth == 0) {
                        if (j == ltIndex + 1) {
                            return false;
                        }

                        closingGtIndex = j;
                        if (j + 1 >= count) {
                            return false;
                        }

                        CsToken next = tokens[j + 1];
                        string nt = next.Text;
                        return next.Kind == CsTokenKind.Identifier ||
                               nt == "(" || nt == "." || nt == "::" || nt == ")" ||
                               nt == "," || nt == ";" || nt == "=" || nt == "[" ||
                               nt == "?" || nt == "{" || nt == "=>" || nt == ">" || nt == ":";
                    }

                    continue;
                }

                bool isValidTypeToken =
                    tok.Kind == CsTokenKind.Identifier ||
                    (tok.Kind == CsTokenKind.Keyword && BuiltinTypeKeywords.Contains(t)) ||
                    t == "." || t == "::" || t == "," || t == "[" || t == "]" || t == "?";

                if (!isValidTypeToken) {
                    return false;
                }
            }

            return false;
        }

        private static List<ArgumentInfo> ParseCallArguments(List<CsToken> tokens, int openParenIdx, out int closeParenIdx) {
            var args = new List<ArgumentInfo>(8);
            int count = tokens.Count - 1;
            closeParenIdx = openParenIdx;
            if (openParenIdx >= count || tokens[openParenIdx].Text != "(") {
                return args;
            }

            int parenDepth = 1;
            int i = openParenIdx + 1;
            var currentArg = new StringBuilder();
            string argName = string.Empty;
            int argLine = i < count ? tokens[i].Line : tokens[openParenIdx].Line;

            while (i < count && parenDepth > 0) {
                CsToken tok = tokens[i];
                if (tok.Text == "(" || tok.Text == "[" || tok.Text == "{") {
                    parenDepth++;
                    currentArg.Append(tok.Text);
                } else if (tok.Text == ")" || tok.Text == "]" || tok.Text == "}") {
                    parenDepth--;
                    if (parenDepth == 0 && tok.Text == ")") {
                        string expr = currentArg.ToString().Trim();
                        if (expr.Length > 0 || argName.Length > 0) {
                            args.Add(new ArgumentInfo(argName, expr, argLine));
                        }

                        closeParenIdx = i;
                        break;
                    }

                    currentArg.Append(tok.Text);
                } else if (tok.Text == "," && parenDepth == 1) {
                    args.Add(new ArgumentInfo(argName, currentArg.ToString().Trim(), argLine));
                    currentArg.Clear();
                    argName = string.Empty;
                    argLine = i + 1 < count ? tokens[i + 1].Line : tok.Line;
                } else if (parenDepth == 1 &&
                           argName.Length == 0 &&
                           currentArg.Length == 0 &&
                           tok.Kind == CsTokenKind.Identifier &&
                           i + 1 < count &&
                           tokens[i + 1].Text == ":") {
                    argName = tok.Text;
                    i++;
                } else {
                    if (currentArg.Length > 0) {
                        currentArg.Append(' ');
                    }

                    currentArg.Append(tok.Text);
                }

                i++;
            }

            return args;
        }
    }
}
