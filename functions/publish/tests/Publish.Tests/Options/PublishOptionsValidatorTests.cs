using Publish.Options;
using Shouldly;
using Xunit;

namespace Publish.Tests.Options;

public class PublishOptionsValidatorTests
{
    private readonly PublishOptionsValidator _validator = new();

    private static PublishOptions ValidOptions() => new()
    {
        Sftp = new SftpOptions { Host = "sftp.example.com", Username = "integration", Password = "secret" },
        InDirectory = "/outbound",
        FilePattern = @"^INV_(?<ts>\d{8}_\d{6})\.zip$",
        ArchiveDirectory = "/outbound/archive",
        Destinations = [new PublishDestination { Container = "invoices", FileNameTemplate = "INV_${$route['ts']}.zip" }],
    };

    [Fact]
    public void Accepts_password_auth()
    {
        var result = _validator.Validate(ValidOptions());
        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors.Select(e => e.ErrorMessage)));
    }

    [Fact]
    public void Accepts_private_key_auth_with_passphrase()
    {
        var options = ValidOptions() with
        {
            Sftp = new SftpOptions { Host = "sftp.example.com", Username = "integration", PrivateKey = "PEM", Passphrase = "p" },
        };
        _validator.Validate(options).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Rejects_password_and_private_key_together()
    {
        var options = ValidOptions() with
        {
            Sftp = new SftpOptions { Host = "h", Username = "u", Password = "p", PrivateKey = "k" },
        };
        var result = _validator.Validate(options);
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.ErrorMessage.Contains("exactly one"));
    }

    [Fact]
    public void Rejects_neither_password_nor_private_key()
    {
        var options = ValidOptions() with { Sftp = new SftpOptions { Host = "h", Username = "u" } };
        _validator.Validate(options).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Rejects_passphrase_without_private_key()
    {
        var options = ValidOptions() with
        {
            Sftp = new SftpOptions { Host = "h", Username = "u", Password = "p", Passphrase = "x" },
        };
        var result = _validator.Validate(options);
        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.ErrorMessage.Contains("passphrase"));
    }

    [Fact]
    public void Requires_archive_directory_only_for_archive_on_success()
    {
        var archiving = ValidOptions() with { ArchiveDirectory = null };
        _validator.Validate(archiving).IsValid.ShouldBeFalse();

        var deleting = ValidOptions() with { OnSuccess = "delete", ArchiveDirectory = null };
        _validator.Validate(deleting).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Rejects_unknown_on_success()
    {
        var options = ValidOptions() with { OnSuccess = "rename" };
        _validator.Validate(options).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Rejects_uncompilable_file_pattern()
    {
        var options = ValidOptions() with { FilePattern = "^INV_(?<ts" };
        _validator.Validate(options).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Rejects_empty_destinations()
    {
        var options = ValidOptions() with { Destinations = [] };
        _validator.Validate(options).IsValid.ShouldBeFalse();
    }
}
