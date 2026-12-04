namespace FSH.Modules.Authorization.Domain;

using FSH.Modules.Authorization.Contracts;

public sealed class OrganizationProjection
{
    private OrganizationProjection() { }

    public OrganizationProjection(OrganizationId id, DateTimeOffset createdAt)
    {
        Id = id;
        CreatedAt = createdAt;
    }

    public OrganizationId Id { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}

public sealed class Folder
{
    private Folder() { }

    public Folder(
        FolderId id,
        OrganizationId organizationId,
        string name,
        bool isRoot,
        DateTimeOffset createdAt,
        Guid? synchronizationId = null,
        FolderId? parentId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (isRoot == (parentId is not null))
        {
            throw new InvalidOperationException("A root has no parent; every non-root folder has exactly one parent.");
        }

        Id = id;
        OrganizationId = organizationId;
        Name = name.Trim();
        IsRoot = isRoot;
        ParentId = parentId;
        CreatedAt = createdAt;
        SynchronizationId = synchronizationId;
    }

    public FolderId Id { get; private set; }
    public OrganizationId OrganizationId { get; private set; }
    public FolderId? ParentId { get; private set; }
    public string Name { get; private set; } = default!;
    public bool IsRoot { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? SynchronizationId { get; private set; }
    public bool IsDeleted { get; private set; }
    public DateTimeOffset? DeletedOnUtc { get; private set; }
    public string? DeletedBy { get; private set; }
    public Guid? DeletionId { get; private set; }

    public static Folder CreateRoot(OrganizationId organizationId, DateTimeOffset createdAt, Guid synchronizationId) =>
        new(FolderId.New(), organizationId, $"{organizationId.Value} files", true, createdAt, synchronizationId);

    public static Folder Create(
        FolderId id,
        OrganizationId organizationId,
        FolderId parentId,
        string name,
        DateTimeOffset createdAt,
        Guid? synchronizationId = null) =>
        new(id, organizationId, name, false, createdAt, synchronizationId, parentId);

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
    }

    public void SoftDelete(string deletedBy, DateTimeOffset deletedAt, Guid deletionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deletedBy);
        if (IsRoot) throw new InvalidOperationException("The organization root cannot be deleted.");
        if (IsDeleted) return;
        IsDeleted = true;
        DeletedBy = deletedBy;
        DeletedOnUtc = deletedAt;
        DeletionId = deletionId;
    }

    public void Restore()
    {
        IsDeleted = false;
        DeletedBy = null;
        DeletedOnUtc = null;
        DeletionId = null;
    }

    public void ChangeParent(Folder parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (IsRoot || parent.Id == Id || parent.OrganizationId != OrganizationId)
        {
            throw new InvalidOperationException("A folder parent must be a different folder in the same organization, and roots cannot be moved.");
        }

        ParentId = parent.Id;
    }
}

public sealed class OrganizationTrashRetention
{
    public const int DefaultRetentionDays = 30;
    public const int MaximumRetentionDays = 3650;

    private OrganizationTrashRetention() { }

    private OrganizationTrashRetention(OrganizationId organizationId, int retentionDays)
    {
        OrganizationId = organizationId;
        RetentionDays = retentionDays;
    }

    public OrganizationId OrganizationId { get; private set; }
    public int RetentionDays { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public string? UpdatedBy { get; private set; }

    public static OrganizationTrashRetention CreateDefault(OrganizationId organizationId) =>
        new(organizationId, DefaultRetentionDays);

    public void Update(int retentionDays, string? updatedBy = null, DateTimeOffset? updatedAt = null)
    {
        if (retentionDays is < 1 or > MaximumRetentionDays)
        {
            throw new ArgumentOutOfRangeException(nameof(retentionDays), "Trash retention must be between 1 and 3650 days.");
        }

        RetentionDays = retentionDays;
        UpdatedBy = updatedBy;
        UpdatedAt = updatedAt;
    }
}

public sealed class RelationshipSynchronization
{
    private RelationshipSynchronization() { }

    private RelationshipSynchronization(Guid operationId, OrganizationId organizationId)
    {
        OperationId = operationId;
        OrganizationId = organizationId;
        Status = RelationshipSynchronizationStatus.Pending;
    }

    public Guid OperationId { get; private set; }
    public OrganizationId OrganizationId { get; private set; }
    public RelationshipSynchronizationStatus Status { get; private set; }
    public string? ZedToken { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }

    public static RelationshipSynchronization Pending(Guid operationId, OrganizationId organizationId) =>
        new(operationId, organizationId);

    public void MarkConfirmed(string zedToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zedToken);
        ZedToken = zedToken.Trim();
        Status = RelationshipSynchronizationStatus.Confirmed;
        LastError = null;
        ConfirmedAt = TimeProvider.System.GetUtcNow();
    }

    public void MarkFailed(string error)
    {
        LastError = error;
        Status = RelationshipSynchronizationStatus.Pending;
        ConfirmedAt = null;
    }
}
