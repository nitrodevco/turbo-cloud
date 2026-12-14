using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;

namespace Turbo.Database.Backups;

/// <summary>
/// Reads tables' rows back out of SQL that puts tables back - a backup <see cref="DatabaseDump"/>
/// wrote, mysqldump's or phpMyAdmin's - without running any of it. Only the <c>INSERT</c> and
/// <c>REPLACE</c> statements of the tables asked for are read: their values as text (a number as
/// it is written), bytes (a hex or binary literal) or null, under the columns the statement names
/// or, when it names none, the columns the file's <c>CREATE TABLE</c> gives the table. A table is
/// in the file when the file creates it or inserts into it, so one backed up empty reads as empty.
/// Every other statement is skipped. What it can't read throws <see cref="InvalidDataException"/>
/// naming the line.
/// </summary>
public static class DatabaseDumpReader
{
    /// <summary>What starts an item of a <c>CREATE TABLE</c> that is not a column.</summary>
    private static readonly HashSet<string> NotColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "PRIMARY",
        "KEY",
        "INDEX",
        "UNIQUE",
        "CONSTRAINT",
        "FULLTEXT",
        "SPATIAL",
        "FOREIGN",
        "CHECK",
    };

    /// <summary>What may stand between <c>INSERT</c> and the table's name, SQLite's <c>OR REPLACE</c> included.</summary>
    private static readonly HashSet<string> InsertWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "LOW_PRIORITY",
        "DELAYED",
        "HIGH_PRIORITY",
        "IGNORE",
        "INTO",
        "OR",
        "REPLACE",
        "ABORT",
        "FAIL",
        "ROLLBACK",
    };

    /// <summary>The longest piece of a statement an error shows.</summary>
    private const int SHOWN_MAX_LENGTH = 40;

    /// <summary>
    /// The rows of <paramref name="tables"/> that <paramref name="text"/> holds, by table, under
    /// the names asked for; a table the file has nothing of is not there.
    /// </summary>
    public static IReadOnlyDictionary<string, DatabaseDumpTable> Read(
        TextReader text,
        IReadOnlyCollection<string> tables,
        CancellationToken ct
    )
    {
        var wanted = new HashSet<string>(tables, StringComparer.OrdinalIgnoreCase);
        var columns = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var rows = new Dictionary<string, List<IReadOnlyDictionary<string, object?>>>(
            StringComparer.OrdinalIgnoreCase
        );
        var sql = new SqlLexer(text);

        for (var token = sql.Next(); token.Kind != TokenKind.End; token = sql.Next())
        {
            ct.ThrowIfCancellationRequested();

            if (token.IsSymbol(';'))
                continue;

            if (token.IsWord("CREATE"))
                ReadCreate(sql, wanted, columns, rows);
            else if (token.IsWord("INSERT") || token.IsWord("REPLACE"))
                ReadInsert(sql, wanted, columns, rows, ct);
            else
            {
                // SQLite's text has no backslash escapes, only a doubled quote; DatabaseDump
                // writes PRAGMA only on SQLite.
                if (token.IsWord("PRAGMA"))
                    sql.BackslashEscapes = false;

                sql.SkipRest(token);
            }
        }

        return rows.ToDictionary(
            x => x.Key,
            x => new DatabaseDumpTable(x.Key, x.Value),
            StringComparer.OrdinalIgnoreCase
        );
    }

    /// <summary>A wanted table's columns, in order, from its <c>CREATE TABLE</c>; anything else created is skipped.</summary>
    private static void ReadCreate(
        SqlLexer sql,
        HashSet<string> wanted,
        Dictionary<string, List<string>> columns,
        Dictionary<string, List<IReadOnlyDictionary<string, object?>>> rows
    )
    {
        var token = sql.Next();

        while (token.IsWord("TEMPORARY") || token.IsWord("TEMP"))
            token = sql.Next();

        if (!token.IsWord("TABLE"))
        {
            sql.SkipRest(token);

            return;
        }

        token = sql.Next();

        // IF NOT EXISTS
        if (token.IsWord("IF"))
        {
            sql.Next();
            sql.Next();
            token = sql.Next();
        }

        var (name, next) = ReadName(sql, token);

        if (name is null || !wanted.TryGetValue(name, out var table) || !next.IsSymbol('('))
        {
            sql.SkipRest(next);

            return;
        }

        var names = new List<string>();

        // Each item at the top level starts with its column's name, or with a key's or a
        // constraint's word, and runs to a comma or the closing bracket.
        for (token = sql.Next(); !token.IsSymbol(')'); token = sql.Next())
        {
            if (
                token.Kind is TokenKind.Identifier or TokenKind.DoubleQuoted
                || (token.Kind == TokenKind.Word && !NotColumns.Contains(token.Text))
            )
                names.Add(token.Text);

            var depth = 0;

            for (token = sql.Next(); ; token = sql.Next())
            {
                if (token.Kind == TokenKind.End)
                    throw new InvalidDataException(
                        $"The file ends inside the CREATE TABLE of {table}."
                    );

                if (token.IsSymbol('('))
                    depth++;
                else if (token.IsSymbol(')') && depth-- == 0)
                    break;
                else if (token.IsSymbol(',') && depth == 0)
                    break;
            }

            if (token.IsSymbol(')'))
                break;
        }

        columns[table] = names;
        rows.TryAdd(table, []);
        sql.SkipRest(token);
    }

    /// <summary>A wanted table's rows from an <c>INSERT</c>; one into anything else is skipped.</summary>
    private static void ReadInsert(
        SqlLexer sql,
        HashSet<string> wanted,
        Dictionary<string, List<string>> columns,
        Dictionary<string, List<IReadOnlyDictionary<string, object?>>> rows,
        CancellationToken ct
    )
    {
        var token = sql.Next();

        while (token.Kind == TokenKind.Word && InsertWords.Contains(token.Text))
            token = sql.Next();

        var (name, next) = ReadName(sql, token);

        if (name is null || !wanted.TryGetValue(name, out var table))
        {
            sql.SkipRest(next);

            return;
        }

        token = next;

        List<string>? named = null;

        if (token.IsSymbol('('))
        {
            named = [];

            for (token = sql.Next(); !token.IsSymbol(')'); token = sql.Next())
            {
                if (token.IsSymbol(','))
                    continue;

                if (
                    token.Kind
                    is not (TokenKind.Identifier or TokenKind.DoubleQuoted or TokenKind.Word)
                )
                    throw Unreadable(sql, table, token);

                named.Add(token.Text);
            }

            token = sql.Next();
        }

        if (!token.IsWord("VALUES") && !token.IsWord("VALUE"))
            throw new InvalidDataException(
                $"Line {sql.Line}: the INSERT into {table} has no VALUES. Only rows written out are read."
            );

        var names = named
            ?? columns.GetValueOrDefault(table)
            ?? throw new InvalidDataException(
                $"Line {sql.Line}: the INSERT into {table} names no columns, and the file does not create the table before it, so its values can't be matched to columns."
            );

        if (!rows.TryGetValue(table, out var list))
            rows[table] = list = [];

        do
        {
            ct.ThrowIfCancellationRequested();

            token = sql.Next();

            if (!token.IsSymbol('('))
                throw Unreadable(sql, table, token);

            var row = new Dictionary<string, object?>(
                names.Count,
                StringComparer.OrdinalIgnoreCase
            );
            var count = 0;

            do
            {
                var value = ReadValue(sql, table);

                if (count < names.Count)
                    row[names[count]] = value;

                count++;
                token = sql.Next();
            } while (token.IsSymbol(','));

            if (!token.IsSymbol(')'))
                throw Unreadable(sql, table, token);

            if (count != names.Count)
                throw new InvalidDataException(
                    $"Line {sql.Line}: a row of {table} has {count} values for {names.Count} columns."
                );

            list.Add(row);
            token = sql.Next();
        } while (token.IsSymbol(','));

        // The statement's end, or what follows its rows (ON DUPLICATE KEY UPDATE ...).
        sql.SkipRest(token);
    }

    /// <summary>A value written out: text, a number's text, bytes or null.</summary>
    private static object? ReadValue(SqlLexer sql, string table)
    {
        var token = sql.Next();

        // A character set's introducer before text: _binary '...', _utf8mb4 '...'.
        if (token.Kind == TokenKind.Word && token.Text.StartsWith('_'))
            token = sql.Next();

        var sign = "";

        if (token.IsSymbol('-') || token.IsSymbol('+'))
        {
            sign = token.IsSymbol('-') ? "-" : "";
            token = sql.Next();

            if (token.Kind != TokenKind.Word || !IsNumber(token.Text))
                throw Unreadable(sql, table, token);
        }

        return token.Kind switch
        {
            TokenKind.String or TokenKind.DoubleQuoted => token.Text,
            TokenKind.Bytes => token.Bytes,
            TokenKind.Word when token.IsWord("NULL") => null,
            TokenKind.Word when token.IsWord("TRUE") => "1",
            TokenKind.Word when token.IsWord("FALSE") => "0",
            TokenKind.Word when IsNumber(token.Text) => sign + token.Text,
            _ => throw Unreadable(sql, table, token),
        };
    }

    /// <summary>A table's name, the last part of a qualified one, and the token after it; null when it is not a name.</summary>
    private static (string? Name, Token Next) ReadName(SqlLexer sql, Token token)
    {
        if (!IsName(token))
            return (null, token);

        var name = token.Text;
        var next = sql.Next();

        // db.table
        while (next.IsSymbol('.'))
        {
            var part = sql.Next();

            if (!IsName(part))
                return (null, part);

            name = part.Text;
            next = sql.Next();
        }

        return (name, next);

        static bool IsName(Token token) =>
            token.Kind is TokenKind.Identifier or TokenKind.DoubleQuoted or TokenKind.Word;
    }

    private static bool IsNumber(string text) =>
        text.Length > 0
        && (char.IsAsciiDigit(text[0]) || text[0] == '.')
        && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    private static InvalidDataException Unreadable(SqlLexer sql, string table, Token token)
    {
        var shown = token.Kind switch
        {
            TokenKind.End => "the end of the file",
            TokenKind.Bytes => "bytes",
            _ =>
                $"\"{(token.Text.Length > SHOWN_MAX_LENGTH ? token.Text[..SHOWN_MAX_LENGTH] + "..." : token.Text)}\"",
        };

        return new InvalidDataException(
            $"Line {sql.Line}: the INSERT into {table} can't be read at {shown}. Only rows of text, numbers, hex and NULL are read."
        );
    }

    private enum TokenKind
    {
        End,
        Word,
        Identifier,
        DoubleQuoted,
        String,
        Bytes,
        Symbol,
    }

    /// <summary>
    /// A piece of SQL: a word (a keyword, a bare name or a number), a name in backticks, text in
    /// double or single quotes, bytes, or one character of punctuation.
    /// </summary>
    private readonly record struct Token(TokenKind Kind, string Text, byte[]? Bytes = null)
    {
        public bool IsWord(string word) =>
            Kind == TokenKind.Word && Text.Equals(word, StringComparison.OrdinalIgnoreCase);

        public bool IsSymbol(char symbol) =>
            Kind == TokenKind.Symbol && Text.Length == 1 && Text[0] == symbol;
    }

    /// <summary>
    /// SQL cut into tokens, a character at a time, with comments and space left out and the line
    /// counted. Text is unescaped as MySQL writes it unless <see cref="BackslashEscapes"/> is off.
    /// </summary>
    private sealed class SqlLexer(TextReader text)
    {
        private const int NONE = -2;

        private int _peeked = NONE;

        /// <summary>Off while a statement is skipped: its text is read past, not kept.</summary>
        private bool _keep = true;

        public int Line { get; private set; } = 1;

        public bool BackslashEscapes { get; set; } = true;

        public Token Next()
        {
            while (true)
            {
                var c = Read();

                switch (c)
                {
                    case < 0:
                        return new(TokenKind.End, "");
                    case '#':
                        SkipLine();
                        continue;
                    case '-' when Peek() == '-':
                        SkipLine();
                        continue;
                    case '/' when Peek() == '*':
                        Read();
                        SkipComment();
                        continue;
                    case '\'':
                        return new(TokenKind.String, Quoted('\'', BackslashEscapes));
                    case '"':
                        return new(TokenKind.DoubleQuoted, Quoted('"', BackslashEscapes));
                    case '`':
                        return new(TokenKind.Identifier, Quoted('`', escapes: false));
                }

                if (char.IsWhiteSpace((char)c))
                    continue;

                if (IsWordPart(c) || (c == '.' && char.IsAsciiDigit((char)Math.Max(0, Peek()))))
                    return Word((char)c);

                return new(TokenKind.Symbol, ((char)c).ToString());
            }
        }

        /// <summary>Reads past the rest of a statement: to its semicolon, unless <paramref name="last"/> was it.</summary>
        public void SkipRest(Token last)
        {
            _keep = false;

            try
            {
                while (last.Kind != TokenKind.End && !last.IsSymbol(';'))
                    last = Next();
            }
            finally
            {
                _keep = true;
            }
        }

        private Token Word(char first)
        {
            var word = new StringBuilder().Append(first);
            var number = char.IsAsciiDigit(first) || first == '.';

            while (Peek() is var c and >= 0)
            {
                // A number's point, and its exponent's sign: 1.5e-3.
                if (
                    IsWordPart(c)
                    || (number && c == '.')
                    || (number && c is '+' or '-' && word[^1] is 'e' or 'E')
                )
                    word.Append((char)Read());
                else
                    break;
            }

            var value = word.ToString();

            // X'cafe' and B'101': bytes, and a number written in bits.
            if (Peek() == '\'' && value is "x" or "X" or "b" or "B")
            {
                Read();

                var digits = Quoted('\'', escapes: false);

                return value is "x" or "X" ? Hex(digits) : Bits(digits);
            }

            if (value.Length > 2 && value[0] == '0' && value[1] is 'x' or 'X')
                return Hex(value[2..]);

            return new(TokenKind.Word, value);
        }

        private Token Hex(string digits)
        {
            if (!_keep)
                return new(TokenKind.Bytes, "", []);

            try
            {
                return new(
                    TokenKind.Bytes,
                    "",
                    Convert.FromHexString(digits.Length % 2 == 0 ? digits : "0" + digits)
                );
            }
            catch (FormatException)
            {
                throw new InvalidDataException($"Line {Line}: {digits} is not hex.");
            }
        }

        private Token Bits(string digits)
        {
            var value = BigInteger.Zero;

            foreach (var digit in digits)
            {
                if (digit is not ('0' or '1'))
                    throw new InvalidDataException($"Line {Line}: {digits} is not bits.");

                value = value * 2 + (digit - '0');
            }

            return new(TokenKind.Word, value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>What a quote holds, up to the quote that closes it; a quote doubled is one quote.</summary>
        private string Quoted(char quote, bool escapes)
        {
            var value = _keep ? new StringBuilder() : null;
            var start = Line;

            while (true)
            {
                var c = Read();

                if (c < 0)
                    throw new InvalidDataException(
                        $"Line {start}: a quote opened here is never closed."
                    );

                if (c == quote)
                {
                    if (Peek() != quote)
                        return value?.ToString() ?? "";

                    Read();
                    value?.Append(quote);

                    continue;
                }

                if (c != '\\' || !escapes)
                {
                    value?.Append((char)c);

                    continue;
                }

                c = Read();

                if (c < 0)
                    throw new InvalidDataException(
                        $"Line {start}: a quote opened here is never closed."
                    );

                // MySQL keeps the backslash of \% and \_, which only LIKE reads.
                if (c is '%' or '_')
                    value?.Append('\\');

                value?.Append(
                    c switch
                    {
                        '0' => '\0',
                        'b' => '\b',
                        'n' => '\n',
                        'r' => '\r',
                        't' => '\t',
                        'Z' => '\x1a',
                        _ => (char)c,
                    }
                );
            }
        }

        private void SkipLine()
        {
            while (Peek() is >= 0 and not '\n')
                Read();
        }

        /// <summary>Past a block comment's end; MySQL's /*! ... */ is skipped as a comment too.</summary>
        private void SkipComment()
        {
            var start = Line;

            while (true)
            {
                var c = Read();

                if (c < 0)
                    throw new InvalidDataException(
                        $"Line {start}: a comment opened here is never closed."
                    );

                if (c == '*' && Peek() == '/')
                {
                    Read();

                    return;
                }
            }
        }

        private static bool IsWordPart(int c) =>
            c >= 0 && (char.IsLetterOrDigit((char)c) || c is '_' or '$' || c > 0x7f);

        private int Peek()
        {
            if (_peeked == NONE)
                _peeked = text.Read();

            return _peeked;
        }

        private int Read()
        {
            var c = Peek();

            _peeked = NONE;

            if (c == '\n')
                Line++;

            return c;
        }
    }
}
