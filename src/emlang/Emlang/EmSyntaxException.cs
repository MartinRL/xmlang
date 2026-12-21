using System;

namespace Emlang;

/// <summary>
/// A text that is not an emlang document: YAML that does not parse, or YAML whose structure
/// the dialect refuses (an unknown key, an element without a type, a test section that holds
/// what it may not). It is the one exception the library throws for a document, it says
/// where (<see cref="Line"/> and <see cref="Column"/>, 1-based, 0 where YAML gives none), and
/// its message carries the line too. It is a <see cref="FormatException"/>, so a consumer
/// that caught that still does.
///
/// Everything a document can get wrong beyond its structure (a type that is not declared, a
/// lifecycle key on the wrong element, a scenario that contradicts the lifecycle) is no
/// exception: it is a finding of <see cref="Linting.Linter"/>, and <see cref="EmSpec.Of(Linting.EmSubDoc)"/>
/// never throws on a document <see cref="Linting.EmAst.Parse"/> accepted.
/// </summary>
public sealed class EmSyntaxException : FormatException
{
    public EmSyntaxException(string message, int line, int column, Exception? inner = null)
        : base(message, inner)
    {
        Line = line;
        Column = column;
    }

    public int Line { get; }

    public int Column { get; }
}
