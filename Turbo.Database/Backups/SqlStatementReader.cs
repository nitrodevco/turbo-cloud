using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Database.Backups;

/// <summary>
/// The statements of a file <see cref="DatabaseDump"/> wrote, one at a time, so a backup of any size is read in
/// little memory. A <c>;</c> ends one unless it is inside a text or a name; the comments between them are left
/// out.
/// </summary>
/// <param name="backslashEscapes">Whether a backslash in a text escapes what follows it, as on MySQL.</param>
internal sealed class SqlStatementReader(TextReader reader, bool backslashEscapes)
{
    private const char NO_QUOTE = '\0';

    private readonly char[] _buffer = new char[64 * 1024];
    private int _at;
    private int _length;

    /// <summary>
    /// The next statement, without its <c>;</c>, or null at the end of the file. Throws
    /// <see cref="InvalidDataException"/> for a file that stops in the middle of one.
    /// </summary>
    public async Task<string?> ReadAsync(CancellationToken ct)
    {
        var statement = new StringBuilder();
        var quote = NO_QUOTE;
        var escaped = false;
        var comment = false;

        while (await FillAsync(ct).ConfigureAwait(false))
        {
            var c = _buffer[_at++];

            if (comment)
                comment = c != '\n';
            else if (statement.Length == 0 && char.IsWhiteSpace(c))
                continue;
            // No statement starts with one, so this is the comment at the top of the file.
            else if (statement.Length == 0 && c == '-')
                comment = true;
            else if (quote == NO_QUOTE && c == ';')
                return statement.ToString();
            else
            {
                statement.Append(c);

                if (escaped)
                    escaped = false;
                else if (quote == NO_QUOTE)
                    quote = c is '\'' or '"' or '`' ? c : NO_QUOTE;
                else if (c == '\\' && backslashEscapes && quote != '`')
                    escaped = true;
                // A quote written twice closes the text and opens it again, which comes to the same.
                else if (c == quote)
                    quote = NO_QUOTE;
            }
        }

        return statement.Length == 0
            ? null
            : throw new InvalidDataException("The file stops in the middle of a statement.");
    }

    private async ValueTask<bool> FillAsync(CancellationToken ct)
    {
        if (_at < _length)
            return true;

        _at = 0;
        _length = await reader.ReadAsync(_buffer, ct).ConfigureAwait(false);

        return _length > 0;
    }
}
