using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Domain;
using Shouldly;
using Xunit;

namespace Authorization.Tests;

public sealed class FolderTrashTests
{
    private static readonly OrganizationId Organization = new("acme");

    [Fact]
    public void SoftDeleteAndRestore_PreserveFolderIdentityAndSynchronization()
    {
        Guid synchronizationId = Guid.CreateVersion7();
        Folder root = Folder.CreateRoot(Organization, DateTimeOffset.UtcNow, Guid.CreateVersion7());
        Folder folder = Folder.Create(FolderId.New(), Organization, root.Id, "Projects", DateTimeOffset.UtcNow, synchronizationId);
        DateTimeOffset deletedAt = DateTimeOffset.UtcNow;
        Guid deletionId = Guid.CreateVersion7();

        folder.SoftDelete("manager", deletedAt, deletionId);
        folder.Restore();

        folder.Id.Value.ShouldNotBe(Guid.Empty);
        folder.SynchronizationId.ShouldBe(synchronizationId);
        folder.IsDeleted.ShouldBeFalse();
        folder.DeletedOnUtc.ShouldBeNull();
        folder.DeletedBy.ShouldBeNull();
        folder.DeletionId.ShouldBeNull();
    }

    [Fact]
    public void RootFolder_CannotBeSoftDeleted()
    {
        Folder root = Folder.CreateRoot(Organization, DateTimeOffset.UtcNow, Guid.CreateVersion7());

        Action act = () => root.SoftDelete("manager", DateTimeOffset.UtcNow, Guid.CreateVersion7());

        act.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public void OrganizationTrashRetention_DefaultsToThirtyDays_AndValidatesChanges()
    {
        OrganizationTrashRetention retention = OrganizationTrashRetention.CreateDefault(Organization);

        retention.RetentionDays.ShouldBe(30);
        retention.Update(1);
        retention.RetentionDays.ShouldBe(1);
        retention.Update(3650);
        retention.RetentionDays.ShouldBe(3650);

        Action zero = () => retention.Update(0);
        Action excessive = () => retention.Update(3651);
        zero.ShouldThrow<ArgumentOutOfRangeException>();
        excessive.ShouldThrow<ArgumentOutOfRangeException>();
    }
}
