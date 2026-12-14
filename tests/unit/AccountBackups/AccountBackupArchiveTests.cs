#pragma warning disable CA2007, CA2000, CA1849
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using Xunit;

namespace GameBot.UnitTests.AccountBackups;

/// <summary>T060: the download file and the import.</summary>
public sealed class AccountBackupArchiveTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-acc-zip-" + Guid.NewGuid().ToString("N"));
  private readonly FileAccountBackupStore _store;
  private readonly FileAccountDataDeclarationStore _declarations;

  public AccountBackupArchiveTests() {
    _store = new FileAccountBackupStore(_root);
    _declarations = new FileAccountDataDeclarationStore(_root);
  }

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private string Temp => Path.Combine(_root, "tmp");

  private AccountBackup MakeBackup() {
    var folder = Path.Combine(_root, "prep");
    Directory.CreateDirectory(Path.Combine(folder, "private", "shared_prefs"));
    var bytes = Encoding.UTF8.GetBytes("<map/>");
    File.WriteAllBytes(Path.Combine(folder, "private", "shared_prefs", "a.xml"), bytes);
    return _store.Create(new AccountBackup {
      Id = Guid.NewGuid().ToString("N"),
      Name = "Main account",
      Note = "farm",
      GameId = "pns",
      GameName = "PNS",
      PackageName = BuiltInAccountDataDeclarations.PuzzlesAndSurvivalPackage,
      SourceInstanceName = "Farm-1",
      GameVersionCode = 70241,
      CreatedAtUtc = DateTimeOffset.UtcNow,
      Files = [new AccountBackupFile { Location = "private", Path = "shared_prefs/a.xml", Size = bytes.Length, Sha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)) }]
    }, folder);
  }

  private byte[] Export(AccountBackup backup) {
    using var stream = new MemoryStream();
    AccountBackupArchive.Export(backup, _store, stream);
    return stream.ToArray();
  }

  private AccountBackupImportResult Import(byte[] zip) {
    using var stream = new MemoryStream(zip);
    return AccountBackupArchive.Import(stream, _declarations, _store, Temp, DateTimeOffset.UtcNow);
  }

  private static byte[] Rewrite(byte[] zip, Action<ZipArchive> change) {
    using var stream = new MemoryStream();
    stream.Write(zip);
    using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true)) change(archive);
    return stream.ToArray();
  }

  private static void Put(ZipArchive zip, string name, string text) {
    zip.GetEntry(name)?.Delete();
    using var writer = new StreamWriter(zip.CreateEntry(name).Open());
    writer.Write(text);
  }

  [Fact]
  public void ExportAndImportGiveTheSameDataWithANewIdAndTheReasonImport() {
    var backup = MakeBackup();
    var result = Import(Export(backup));

    result.ErrorCode.Should().BeNull(result.Details);
    var copy = result.Backup!;
    copy.Id.Should().NotBe(backup.Id);
    copy.Reason.Should().Be(AccountBackupReasons.Import);
    copy.ImportedAtUtc.Should().NotBeNull();
    copy.Name.Should().Be(backup.Name);
    copy.Note.Should().Be("farm");
    copy.Files.Should().BeEquivalentTo(backup.Files);
    File.ReadAllText(_store.GetFilePath(copy.Id, copy.Files[0])).Should().Be("<map/>");
    Directory.GetDirectories(Temp).Should().BeEmpty();
    AccountBackupArchive.FileName(backup).Should().StartWith("Main_account-").And.EndWith(".gbaccount.zip");
  }

  [Fact]
  public void ImportRefusesAFileThatIsNotAZip() => Import([1, 2, 3]).ErrorCode.Should().Be(AccountErrorCodes.InvalidBackupFile);

  [Fact]
  public void ImportRefusesAZipWithNoMetadata() =>
    Import(Rewrite(Export(MakeBackup()), z => z.GetEntry("backup.json")!.Delete())).ErrorCode.Should().Be(AccountErrorCodes.InvalidBackupFile);

  [Fact]
  public void ImportRefusesAnUnknownFormatVersion() {
    var zip = Export(MakeBackup());
    var meta = ReadMeta(zip).Replace("\"formatVersion\": 1", "\"formatVersion\": 99", StringComparison.Ordinal);
    Import(Rewrite(zip, z => Put(z, "backup.json", meta))).ErrorCode.Should().Be(AccountErrorCodes.InvalidBackupFile);
  }

  [Fact]
  public void ImportRefusesABadPathAndAnExtraEntry() {
    var zip = Export(MakeBackup());
    var meta = ReadMeta(zip).Replace("shared_prefs/a.xml", "../a.xml", StringComparison.Ordinal);
    Import(Rewrite(zip, z => Put(z, "backup.json", meta))).ErrorCode.Should().Be(AccountErrorCodes.InvalidBackupPath);
    Import(Rewrite(zip, z => Put(z, "../../evil.txt", "x"))).ErrorCode.Should().Be(AccountErrorCodes.InvalidBackupPath);
  }

  [Fact]
  public void ImportRefusesAChangedFile() =>
    Import(Rewrite(Export(MakeBackup()), z => Put(z, "files/private/shared_prefs/a.xml", "<map>x</map>"))).ErrorCode.Should().Be(AccountErrorCodes.BackupCheckFailed);

  [Fact]
  public void ImportRefusesAnUnknownGame() {
    var zip = Export(MakeBackup());
    var meta = ReadMeta(zip).Replace(BuiltInAccountDataDeclarations.PuzzlesAndSurvivalPackage, "com.example.unknown", StringComparison.Ordinal);
    Import(Rewrite(zip, z => Put(z, "backup.json", meta))).ErrorCode.Should().Be(AccountErrorCodes.GameNotSupported);
  }

  private static string ReadMeta(byte[] zip) {
    using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
    using var reader = new StreamReader(archive.GetEntry("backup.json")!.Open());
    return reader.ReadToEnd();
  }
}
