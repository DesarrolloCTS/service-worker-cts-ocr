namespace GestorDocumentosWorker.Entities
{
    public enum Role
    {
        SUPER_ADMIN,
        ADMIN,
        IN_CHARGE,
        CAPTURER,
        VIEWER
    }

    public enum Gender
    {
        MALE,
        FEMALE
    }

    public enum ACTIONS
    {
        CREATE,
        UPDATE,
        DOWNLOAD,
        READ,
        VIEW,
        EDIT,
        DELETE,
        RESTORE,
        REVERTED,
        COMMIT,
        ACCEPT,
        SHARED,
        SEND,
        ACCESS
    }
}
