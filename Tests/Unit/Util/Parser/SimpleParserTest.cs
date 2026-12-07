using FluentAssertions;
using Helion.Util.Parser;
using Xunit;

namespace Helion.Tests.Unit.Util.Parser;

public class SimpleParserTest
{
    [Fact(DisplayName = "Gets the current line")]
    public void GetCurrentLineTest()
    {
        const string data = @"Line1
Line2";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.GetCurrentLine().Should().Be(0);
        parser.ConsumeString();
        parser.GetCurrentLine().Should().Be(1);
    }

    [Fact(DisplayName = "Check if done")]
    public void IsDoneTest()
    {
        const string data = @"Line1
Line2";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.IsDone().Should().BeFalse();
        parser.ConsumeString();
        parser.IsDone().Should().BeFalse();
        parser.ConsumeString();
        parser.IsDone().Should().BeTrue();
    }

    [Fact(DisplayName = "Can peek")]
    public void PeekTest()
    {
        const string data = @"Line1
Line2";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.Peek('L').Should().BeTrue();
        parser.Peek('l').Should().BeTrue();

        parser.Peek("Line1").Should().BeTrue();
        parser.Peek("Line1").Should().BeTrue();
    }

    [Fact(DisplayName = "Consumes strings")]
    public void ConsumeStringTest()
    {
        const string data = @"Line1 Data1
Line2 Data2";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("Line1");
        parser.ConsumeString().Should().Be("Data1");
        parser.GetCurrentLine().Should().Be(1);
        parser.ConsumeString().Should().Be("Line2");
        parser.ConsumeString().Should().Be("Data2");
    }

    [Fact(DisplayName = "Consumes strings with equality")]
    public void ConsumeStringEqualTest()
    {
        const string data = @"Line1 Data1
Line2 Data2";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString("Line1");
        parser.ConsumeString("data1");
        parser.ConsumeString("line2");
        parser.ConsumeString("data2");
    }

    [Fact(DisplayName = "Consumes integers")]
    public void ConsumeIntegerTest()
    {
        const string data = "1 2 3 69";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeInteger().Should().Be(1);
        parser.ConsumeInteger().Should().Be(2);
        parser.ConsumeInteger().Should().Be(3);
        parser.ConsumeInteger().Should().Be(69);
    }

    [Fact(DisplayName = "Consumes booleans")]
    public void ConsumeBoolTest()
    {
        const string data = "true false True False";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeBool().Should().BeTrue();
        parser.ConsumeBool().Should().BeFalse();
        parser.ConsumeBool().Should().BeTrue();
        parser.ConsumeBool().Should().BeFalse();
    }

    [Fact(DisplayName = "Consumes characters")]
    public void ConsumeCharTest()
    {
        const string data = "t e s t test";
        SimpleParser parser = new();
        parser.Parse(data);

        foreach (char c in "TeSt")
            parser.Consume(c);

        bool success = false;
        try
        {
            parser.Consume('T');
        }
        catch (ParserException)
        {
            success = true;
        }

        success.Should().BeTrue();
    }

    [Fact(DisplayName = "Consumes lines")]
    public void ConsumeLineTest()
    {
        const string data = @"Line1 Data1
            Line2 Data2 Data22";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.GetCurrentLine().Should().Be(0);
        parser.ConsumeLine().Should().Be("Line1 Data1");
        parser.GetCurrentLine().Should().Be(1);
        parser.ConsumeString().Should().Be("Line2");
        parser.ConsumeLine().Should().Be("Data2 Data22");
    }

    [Fact(DisplayName = "Consumes lines with comments")]
    public void ConsumeLineWithComments()
    {
        const string data = @"Line1 Data1 //comment1
            Line2 Data2 Data22 //comment2
            {
                test; //important
            }";
        SimpleParser parser = new();
        parser.Parse(data);

        string[] checkTokens = ["Line1", "Data1", "Line2", "Data2", "Data22", "{", "test", ";", "}"];
        foreach (var token in checkTokens)
            parser.ConsumeString().Should().Be(token);

        parser = new();
        parser.Parse(data);

        parser.GetCurrentLine().Should().Be(0);
        parser.ConsumeLine().Should().Be("Line1 Data1");
        parser.GetCurrentLine().Should().Be(1);
        parser.ConsumeLine().Should().Be("Line2 Data2 Data22");
        parser.GetCurrentLine().Should().Be(2);
        parser.ConsumeLine().Should().Be("{");
        parser.GetCurrentLine().Should().Be(3);
        parser.ConsumeLine().Should().Be("test;");
        parser.GetCurrentLine().Should().Be(4);
        parser.ConsumeLine().Should().Be("}");
    }


    [Fact(DisplayName = "Starts with multiple line returns")]
    public void MultipleLineReturns()
    {
        const string data = @"

Line1 Data1";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("Line1");
        parser.ConsumeString().Should().Be("Data1");
    }

    [Fact(DisplayName = "Consume single line comment on its own line")]
    public void SingleLineCommentTest()
    {
        const string data = @"Line1 Data1
             //This is a comment
             Line2 Data2";
        SimpleParser parser = new();
        parser.Parse(data);

        foreach (string s in new[] { "Line1", "Data1", "Line2", "Data2" })
            parser.ConsumeString().Should().Be(s);
    }

    [Fact(DisplayName = "Consume single line comment at the end of a line")]
    public void SingleLineCommentMiddleTest()
    {
        const string data = @"Line1 //This is a comment Data1
            Line2 Data2";
        SimpleParser parser = new();
        parser.Parse(data);

        foreach (string s in new[] { "Line1", "Line2", "Data2" })
            parser.ConsumeString().Should().Be(s);
    }

    [Fact(DisplayName = "Consume multiline comment as a single line")]
    public void CommentMultiLineTest()
    {
        const string data = @"Line1 Data1
            /* This is a comment */
            Line2 Data2";
        SimpleParser parser = new();
        parser.Parse(data);

        foreach (string s in new[] { "Line1", "Data1", "Line2", "Data2" })
            parser.ConsumeString().Should().Be(s);
    }

    [Fact(DisplayName = "Consume multiline comment over multiple lines")]
    public void CommentMultiLineTest2()
    {
        const string data = @"Line1 Data1
            /* This is a comment
                that spans
                multiple lines */
            Line2 Data2";
        SimpleParser parser = new();
        parser.Parse(data);

        foreach (string s in new[] { "Line1", "Data1", "Line2", "Data2" })
            parser.ConsumeString().Should().Be(s);
    }

    [Fact(DisplayName = "Consume multiline comment with all asterisks")]
    public void CommentMultiLineTest3()
    {
        const string data = @"Line1 Data1
            /*******/
            Line2 Data2";
        SimpleParser parser = new();
        parser.Parse(data);

        foreach (string s in new[] { "Line1", "Data1", "Line2", "Data2" })
            parser.ConsumeString().Should().Be(s);
    }

    [Fact(DisplayName = "Consume multiline in between valid lines")]
    public void CommentMultiLineMiddle()
    {
        const string data = @"Line1 /*lol comment*/ Data1";
        SimpleParser parser = new();
        parser.Parse(data);

        foreach (string s in new[] { "Line1", "Data1" })
            parser.ConsumeString().Should().Be(s);
    }

    [Fact(DisplayName = "Consume string with quotes")]
    public void TestQuote()
    {
        const string data = @"Line1 ""data with spaces"" Data1";
        SimpleParser parser = new();
        parser.Parse(data);

        foreach (string s in new[] { "Line1", "data with spaces", "Data1" })
            parser.ConsumeString().Should().Be(s);
    }


    [Fact(DisplayName = "Consume string with start and end quotes")]
    public void TestQuote2()
    {
        const string data = @"""data with spaces""";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("data with spaces");
    }

    [Fact(DisplayName = "Consume string with multiple quoted strings")]
    public void TestQuote3()
    {
        const string data = "\"data 1\"\"data 2\"";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("data 1");
        parser.ConsumeString().Should().Be("data 2");
    }

    [Fact(DisplayName = "Consume string with multiple quoted integers")]
    public void TestQuote4()
    {
        const string data = "Thing = \"1 2\" \"3 4\"";
        SimpleParser parser = new SimpleParser();
        parser.Parse(data);

        foreach (string s in new[] { "Thing", "=", "1 2", "3 4" })
            parser.ConsumeString().Should().Be(s);
    }

    [Fact(DisplayName = "Consume special tokens with strings and integers")]
    public void TestSpecial()
    {
        const string data = @"item{thing=1}";
        SimpleParser parser = new();
        parser.Parse(data);

        foreach (string s in new[] { "item", "{", "thing", "=", "1", "}" })
            parser.ConsumeString().Should().Be(s);
    }

    [Fact(DisplayName = "Consume special tokens with strings and integers over multiple lines")]
    public void TestBrace2()
    {
        const string data = @"item
        {
            thing = 1
        }";
        SimpleParser parser = new();
        parser.Parse(data);

        foreach (string s in new[] { "item", "{", "thing", "=", "1", "}" })
            parser.ConsumeString().Should().Be(s);
    }

    [Fact(DisplayName = "Consume multiline string if not terminated with quotes in the same line")]
    public void TestMultilineString()
    {
        const string data = "YES1,\"Did you like\nthe new\nssg?\"";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("YES1");
        parser.ConsumeString().Should().Be(",");
        parser.ConsumeString().Should().Be("Did you like\nthe new\nssg?");
    }

    [Fact(DisplayName = "Consume multiline string if not terminated with quotes in the same line with semicolon")]
    public void TestMultilineStringWithSemicolon()
    {
        string data = "QUITMSG = \"Are you sure you want to\nquit this great game?\";";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("QUITMSG");
        parser.ConsumeString().Should().Be("=");
        parser.ConsumeString().Should().Be("Are you sure you want to\nquit this great game?");
        parser.ConsumeString().Should().Be(";");
        parser.IsDone().Should().Be(true);
    }

    [Fact(DisplayName = "Single line comment inside quotes is ignored")]
    public void SingleLineCommentInsideQuotesIsIgnored()
    {
        string data = @"//comment
exittext 
""
test1
http://someurl.com
""";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("exittext");
        parser.ConsumeString().Replace("\r\n", "\n").Should().Be("\ntest1\nhttp://someurl.com\n");
        parser.IsDone().Should().Be(true);
    }

    [Fact(DisplayName = "Multi line comment inside quotes is ignored")]
    public void MultiLineCommentInsideQuotesIsIgnored()
    {
        string data = @"/*comment
here
*/
exittext 
""
test1
hello/*notacomment*/
test2
""
test3";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("exittext");
        parser.ConsumeString().Replace("\r\n", "\n").Should().Be("\ntest1\nhello/*notacomment*/\ntest2\n");
        parser.ConsumeString().Should().Be("test3");
        parser.IsDone().Should().Be(true);
    }

    [Fact(DisplayName = "Multiline comment with single line comment is ignored")]
    public void MultiLineCommentWithSingleLineCommentIsIgnored()
    {
        string data = @"/*comment
here
// comment
line // end of line comment
*/
exittext 
";
        SimpleParser parser = new();
        parser.Parse(data);
        parser.ConsumeString().Should().Be("exittext");
    }

    [Fact(DisplayName = "Multiline comment with single quote")]
    public void MultilineCommentWithSingleQuote()
    {
        string data = @"/*comment
""here
// comment
*/
exittext 
";
        SimpleParser parser = new();
        parser.Parse(data);
        parser.ConsumeString().Should().Be("exittext");
    }

    [Fact(DisplayName = "Multiline intermission text with blank lines parses correctly")]
    public void MultiLineIntermissionTextWithBlankLinesParses()
    {
        string data = @"E1TEXT = ""Multiline text blocks

should still work even with blank lines...

I hope this parses"";";

        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("E1TEXT");
        parser.ConsumeString().Should().Be("=");
        parser.ConsumeString().Replace("\r\n", "\n").Should().Be("Multiline text blocks\n\nshould still work even with blank lines...\n\nI hope this parses");
        parser.ConsumeString().Should().Be(";");
        parser.IsDone().Should().Be(true);
    }

    // e.g. Going Down
    [Fact(DisplayName = "Multiline MAPINFO exittext with blank lines parses correctly")]
    public void MultiLineExitTextWithBlankLinesParses()
    {
        string data = @"
exittext ""*RING RING*

HELLO?
YEAH, I BROKE THE PARSER...""
";
        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("exittext");
        parser.ConsumeString().Replace("\r\n", "\n").Should().Be("*RING RING*\n\nHELLO?\nYEAH, I BROKE THE PARSER...");
        parser.IsDone().Should().Be(true);
    }

    [Fact(DisplayName = "Multiline comment on single line")]
    public void MultilineCommentOnSingleLine()
    {
        string data = @"
/* ------------------------- */
something

/* ------------------------- */";

        SimpleParser parser = new();
        parser.Parse(data);

        parser.ConsumeString().Should().Be("something");
        parser.IsDone().Should().BeTrue();
    }
}
