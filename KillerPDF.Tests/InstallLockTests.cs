using System.ComponentModel;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using KillerFamily.Deployment;
using Xunit;

namespace KillerPDF.Tests;

/// <summary>The machine-wide lock every install and update takes (Services/InstallerExitCodes.cs).</summary>
public sealed class InstallLockTests
{
    private readonly string _product = "KillerPDFTest" + Guid.NewGuid().ToString("N");
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "KillerPDF lock");

    // A mutex belongs to a thread, so a second install is another thread here.
    private Exception? SecondInstall(string directory)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { InstallerExitCodes.Acquire(_product, directory).Dispose(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.Start();
        thread.Join();
        return failure;
    }

    [Fact]
    public void OneFolderTakesOneInstallAtATime()
    {
        using (InstallerExitCodes.Acquire(_product, Folder))
        {
            var refused = Assert.IsType<Win32Exception>(SecondInstall(Folder.ToUpperInvariant() + Path.DirectorySeparatorChar));
            Assert.Equal(InstallerExitCodes.Busy, refused.NativeErrorCode);
            Assert.Null(SecondInstall(Folder + " 2"));
        }
        Assert.Null(SecondInstall(Folder));
    }

    [Fact]
    public void OnlyTheInstallingAccountAdministratorsAndSystemCanOpenTheLock()
    {
        using (InstallerExitCodes.Acquire(_product, Folder))
        {
            using var mutex = MutexAcl.OpenExisting(InstallerExitCodes.MutexName(_product, Folder), MutexRights.ReadPermissions);
            var security = mutex.GetAccessControl();
            Assert.True(security.AreAccessRulesProtected);
            var allowed = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<MutexAccessRule>()
                .Select(rule => rule.IdentityReference.Value).ToHashSet();
            Assert.Equal(new HashSet<string>
            {
                WindowsIdentity.GetCurrent().User!.Value,
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null).Value,
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null).Value,
            }, allowed);
        }
    }
}
