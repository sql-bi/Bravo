using System;
using System.IO;
using System.Linq;
using Bravo.Desktop.Telemetry;
using Xunit;

namespace Bravo.Desktop.Tests.Telemetry;

public sealed class PersonalDataRedactorTests
{
    private readonly PersonalDataRedactor _redactor = new(@"C:\Users\jdoe\", "jdoe", "LAPTOP-42");

    [Fact]
    public void Redact_PathInTheUserProfile_ReplacesTheProfileDirectory()
    {
        var text = _redactor.Redact(@"Could not find file 'c:\users\JDOE\AppData\Local\Bravo\usersettings.json'.");

        Assert.Equal(@"Could not find file '%USERPROFILE%\AppData\Local\Bravo\usersettings.json'.", text);
    }

    [Fact]
    public void Redact_UserNameAndComputerName_ReplacesThem()
    {
        var text = _redactor.Redact(@"Login failed for user 'CONTOSO\jdoe' on laptop-42.");

        Assert.Equal(@"Login failed for user 'CONTOSO\%USERNAME%' on %COMPUTERNAME%.", text);
    }

    [Fact]
    public void Redact_NameInsideAnotherWord_LeavesTheWordUnchanged()
    {
        Assert.Equal("The jdoe2 table.", _redactor.Redact("The jdoe2 table."));
    }

    // The profile directory of another user, whose name starts with the name of this user.
    [Fact]
    public void Redact_DirectoryThatStartsWithTheUserProfile_LeavesItUnchanged()
    {
        var redactor = new PersonalDataRedactor(@"C:\Users\jo", "jo", "LAPTOP-42");
        const string Text = @"Could not open 'C:\Users\john\data.pbix'.";

        Assert.Equal(Text, redactor.Redact(Text));
    }

    // Windows truncates the NetBIOS name of a computer to 15 characters. The DNS host name is the whole name.
    [Fact]
    public void Redact_DnsHostNameLongerThanTheNetBiosName_ReplacesTheWholeName()
    {
        var redactor = new PersonalDataRedactor(@"C:\Users\jdoe", "jdoe", "FINANCE-LAPTOP-", "finance-laptop-0042");

        var text = redactor.Redact(@"The path '\\finance-laptop-0042\share' was not found.");

        Assert.Equal(@"The path '\\%COMPUTERNAME%\share' was not found.", text);
    }

    // Windows uses the short form of the profile directory in the TEMP environment variable when the directory
    // name has a space.
    [Fact]
    public void Redact_ShortFormOfTheUserProfilePath_ReplacesIt()
    {
        var redactor = new PersonalDataRedactor([@"C:\Users\John Doe", @"C:\Users\JOHNDO~1"], "John Doe", ["LAPTOP-42"]);

        var text = redactor.Redact(@"Could not find file 'C:\Users\JOHNDO~1\AppData\Local\Temp\export.tmp'.");

        Assert.Equal(@"Could not find file '%USERPROFILE%\AppData\Local\Temp\export.tmp'.", text);
    }

    [Fact]
    public void Create_CurrentUser_ReplacesTheUserProfilePathAndTheComputerName()
    {
        var redactor = PersonalDataRedactor.Create();
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var text = redactor.Redact($"Could not open '{userProfile}\\model.pbix' on {Environment.MachineName}.");

        Assert.Equal(@"Could not open '%USERPROFILE%\model.pbix' on %COMPUTERNAME%.", text);
    }

    [Theory]
    [InlineData("pii")]
    [InlineData("oii")]
    [InlineData("euii")]
    [InlineData("eupi")]
    [InlineData("conn")]
    public void Redact_TextInASensitiveTag_ReplacesTheTextAndKeepsTheTag(string tag)
    {
        var text = _redactor.Redact($"Cannot connect to <{tag}>secret</{tag}>.");

        Assert.Equal($"Cannot connect to <{tag}>[REDACTED]</{tag}>.", text);
    }

    [Fact]
    public void Redact_TagsInAnyCaseAcrossLines_RedactsEachTag()
    {
        var text = _redactor.Redact("<PII>first\nline</PII> kept <conn>second</conn>");

        Assert.Equal("<PII>[REDACTED]</PII> kept <conn>[REDACTED]</conn>", text);
    }

    [Theory]
    [InlineData("No tag at all.")]
    [InlineData("<pii>Not closed.")]
    [InlineData("<html>Another tag.</html>")]
    public void Redact_NoClosedSensitiveTag_ReturnsTheTextUnchanged(string text)
    {
        Assert.Equal(text, _redactor.Redact(text));
    }

    [Fact]
    public void Redact_TagScanTimesOut_ReturnsOnlyTheRedactedMarker()
    {
        // With unclosed tags, every opening tag makes the regular expression scan to the end of the text. A
        // text with 50,000 of them takes longer than the one-second time limit.
        var text = string.Concat(Enumerable.Repeat("<pii>secret ", 50_000));

        Assert.Equal("[REDACTED]", _redactor.Redact(text));
    }

    // The web UI removes the same tags when the user copies an error message.
    [Fact]
    public void SensitiveTagNames_Always_MatchTheTagsThatTheWebUIRemoves()
    {
        var utils = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "web", "helpers", "utils.ts"));

        Assert.Contains($"/<({PersonalDataRedactor.SensitiveTagNames})>", utils, StringComparison.Ordinal);
    }
}
