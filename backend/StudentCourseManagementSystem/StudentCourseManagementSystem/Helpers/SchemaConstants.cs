namespace StudentCourseManagementSystem.Helpers;

public static class SchemaConstants
{
    public const int SchemaLockId = 123456; // Unique lock ID for schema initialization
    public const string SchemaFileName = "Database/Schema.sql"; // Path to the schema SQL file
    public const string DatabaseDoesNotExistErrorCode = "3D000"; // PostgreSQL error code for "database does not exist"
}
