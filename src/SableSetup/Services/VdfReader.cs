namespace SableSetup.Services;

sealed class VdfNode
{
    public string? Value { get; init; }
    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
}

static class VdfReader
{
    public static VdfNode Parse(string text) => new Parser(text).ParseRoot();

    sealed class Parser
    {
        readonly string _text;
        int _index;

        public Parser(string text) => _text = text;

        public VdfNode ParseRoot()
        {
            var node = new VdfNode();
            ParseMembers(node, stopOnBrace: false);
            return node;
        }

        void ParseMembers(VdfNode node, bool stopOnBrace)
        {
            while (true)
            {
                Skip();
                if (_index >= _text.Length)
                    return;
                char c = _text[_index];
                if (stopOnBrace && c == '}')
                    return;
                if (c != '"')
                    return;

                var key = ReadString();
                Skip();
                if (_index >= _text.Length)
                    return;
                if (_text[_index] == '{')
                    node.Children[key] = ParseObject();
                else if (_text[_index] == '"')
                    node.Children[key] = new VdfNode { Value = ReadString() };
                else
                    return;
            }
        }

        VdfNode ParseObject()
        {
            Expect('{');
            var node = new VdfNode();
            ParseMembers(node, stopOnBrace: true);
            Skip();
            if (_index < _text.Length && _text[_index] == '}')
                _index++;
            return node;
        }

        string ReadString()
        {
            Expect('"');
            var buffer = new System.Text.StringBuilder();
            while (_index < _text.Length)
            {
                char c = _text[_index++];
                if (c == '\\' && _index < _text.Length)
                {
                    char escaped = _text[_index++];
                    buffer.Append(escaped switch
                    {
                        'n' => '\n',
                        't' => '\t',
                        _ => escaped
                    });
                    continue;
                }

                if (c == '"')
                    break;
                buffer.Append(c);
            }

            return buffer.ToString();
        }

        void Skip()
        {
            while (_index < _text.Length)
            {
                char c = _text[_index];
                if (char.IsWhiteSpace(c))
                {
                    _index++;
                    continue;
                }

                if (c == '/' && _index + 1 < _text.Length && _text[_index + 1] == '/')
                {
                    _index += 2;
                    while (_index < _text.Length && _text[_index] != '\n')
                        _index++;
                    continue;
                }

                return;
            }
        }

        void Expect(char c)
        {
            Skip();
            if (_index >= _text.Length || _text[_index] != c)
                throw new FormatException($"VDF expected '{c}'.");
            _index++;
        }
    }
}
