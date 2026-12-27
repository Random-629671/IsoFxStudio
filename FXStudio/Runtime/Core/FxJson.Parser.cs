using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FxStudio.Core {
    public static partial class FxJson {
        private sealed class Parser {
            private const int MaxDepth = 64;

            private readonly string _src;
            private int _pos;
            private int _depth;

            public Parser(string src) {
                _src = src;
                _pos = 0;
                _depth = 0;
            }

            public void EnsureEndOfInput() {
                SkipWhitespace();
                if (_pos < _src.Length) {
                    throw new FormatException($"Unexpected trailing character '{_src[_pos]}' at index {_pos}.");
                }
            }

            public object ParseValue() {
                SkipWhitespace();
                if (_pos >= _src.Length) {
                    throw new FormatException($"Unexpected end of JSON input at index {_pos}.");
                }

                char c = _src[_pos];
                return c switch {
                    '{' => ParseObject(),
                    '[' => ParseArray(),
                    '"' => ParseString(),
                    't' or 'f' => ParseBool(),
                    'n' => ParseNull(),
                    _ => ParseNumber()
                };
            }

            private Dictionary<string, object> ParseObject() {
                if (++_depth > MaxDepth) {
                    throw new FormatException($"JSON nesting depth exceeded maximum limit of {MaxDepth} at index {_pos}.");
                }

                try {
                    var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                    _pos++;
                    SkipWhitespace();
                    if (_pos < _src.Length && _src[_pos] == '}') {
                        _pos++;
                        return dict;
                    }

                    while (_pos < _src.Length) {
                        SkipWhitespace();
                        if (_pos >= _src.Length || _src[_pos] != '"') {
                            throw new FormatException($"Expected JSON string key at index {_pos}.");
                        }

                        string key = ParseString();
                        SkipWhitespace();
                        if (_pos >= _src.Length || _src[_pos] != ':') {
                            throw new FormatException($"Expected ':' after key '{key}' at index {_pos}.");
                        }

                        _pos++;
                        dict[key] = ParseValue();
                        SkipWhitespace();
                        if (_pos < _src.Length && _src[_pos] == ',') {
                            _pos++;
                            continue;
                        }

                        if (_pos < _src.Length && _src[_pos] == '}') {
                            _pos++;
                            return dict;
                        }

                        throw new FormatException($"Unexpected character in JSON object at index {_pos}.");
                    }

                    throw new FormatException("Unterminated JSON object.");
                } finally {
                    _depth--;
                }
            }

            private List<object> ParseArray() {
                if (++_depth > MaxDepth) {
                    throw new FormatException($"JSON nesting depth exceeded maximum limit of {MaxDepth} at index {_pos}.");
                }

                try {
                    var list = new List<object>();
                    _pos++;
                    SkipWhitespace();
                    if (_pos < _src.Length && _src[_pos] == ']') {
                        _pos++;
                        return list;
                    }

                    while (_pos < _src.Length) {
                        list.Add(ParseValue());
                        SkipWhitespace();
                        if (_pos < _src.Length && _src[_pos] == ',') {
                            _pos++;
                            continue;
                        }

                        if (_pos < _src.Length && _src[_pos] == ']') {
                            _pos++;
                            return list;
                        }

                        throw new FormatException($"Unexpected character in JSON array at index {_pos}.");
                    }

                    throw new FormatException("Unterminated JSON array.");
                } finally {
                    _depth--;
                }
            }

            private string ParseString() {
                _pos++;
                var sb = new StringBuilder();
                while (_pos < _src.Length) {
                    char c = _src[_pos++];
                    if (c == '"') {
                        return sb.ToString();
                    }

                    if (c == '\\') {
                        if (_pos >= _src.Length) {
                            throw new FormatException("Unterminated escape sequence in JSON string.");
                        }

                        char esc = _src[_pos++];
                        switch (esc) {
                            case '"':
                                sb.Append('"');
                                break;
                            case '\\':
                                sb.Append('\\');
                                break;
                            case '/':
                                sb.Append('/');
                                break;
                            case 'b':
                                sb.Append('\b');
                                break;
                            case 'f':
                                sb.Append('\f');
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
                            case 'u':
                                if (_pos + 4 > _src.Length) {
                                    throw new FormatException("Invalid unicode escape in JSON string.");
                                }

                                string hex = _src.Substring(_pos, 4);
                                _pos += 4;
                                sb.Append((char)Convert.ToInt32(hex, 16));
                                break;
                            default:
                                sb.Append(esc);
                                break;
                        }
                    } else {
                        sb.Append(c);
                    }
                }

                throw new FormatException("Unterminated JSON string.");
            }

            private bool ParseBool() {
                if (_src.IndexOf("true", _pos, StringComparison.Ordinal) == _pos) {
                    _pos += 4;
                    return true;
                }

                if (_src.IndexOf("false", _pos, StringComparison.Ordinal) == _pos) {
                    _pos += 5;
                    return false;
                }

                throw new FormatException($"Invalid boolean literal at index {_pos}.");
            }

            private object ParseNull() {
                if (_src.IndexOf("null", _pos, StringComparison.Ordinal) == _pos) {
                    _pos += 4;
                    return null;
                }

                throw new FormatException($"Invalid null literal at index {_pos}.");
            }

            private object ParseNumber() {
                int start = _pos;
                bool isFloat = false;
                while (_pos < _src.Length) {
                    char c = _src[_pos];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+') {
                        _pos++;
                    } else if (c == '.' || c == 'e' || c == 'E') {
                        isFloat = true;
                        _pos++;
                    } else {
                        break;
                    }
                }

                string slice = _src.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(slice, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lval)) {
                    return lval;
                }

                if (double.TryParse(slice, NumberStyles.Float, CultureInfo.InvariantCulture, out double dval)) {
                    return dval;
                }

                throw new FormatException($"Invalid number '{slice}' at index {start}.");
            }

            private void SkipWhitespace() {
                while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos])) {
                    _pos++;
                }
            }
        }
    }
}
