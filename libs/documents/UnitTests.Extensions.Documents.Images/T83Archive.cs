namespace UnitTests.Extensions.Documents.Images;

/// <summary>
/// Where the ITU-T T.83 compliance test data comes from and the SHA-256 of the archive the tests were written against.
/// The CI workflow keys its cache of the archive on this file, so a change of either value starts with a fresh
/// download; keep anything else out of it.
/// </summary>
internal static class T83Archive
{
    public const string Url = "https://www.itu.int/wftp3/Public/t/testsignal/SpeImage/T83/v1994_11/T83_data_files.zip";
    public const string Sha256 = "9f5ed0a74a3087c6c93f4cbb0bd5128c2a87b128e4f59f5b6649e32941da7069";
}
