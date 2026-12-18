namespace Web.Server.DTOs
{
    public class UserDTO : IEquatable<UserDTO?>
    {
        public int ID { get; set; }

        public required string FirstName { get; set; }

        public required string LastName { get; set; }

        public required string Email { get; set; }

        public bool IsActive { get; set; }

        /// <summary>
        /// An Admin has locked this user's contributions: Custodians may see them but not change them.
        /// </summary>
        public bool ContributionsLocked { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime LastUpdate { get; set; }

        public DateTime? LastLogin { get; set; }
    public DateTime? LastActive { get; set; }

        public List<string> Roles { get; set; }

        /// <summary>
        /// The user's access and contribution totals. Filled by UsersController; null when not loaded.
        /// </summary>
        public ContributionSummaryDTO? ContributionSummary { get; set; }

        public override bool Equals(object? obj)
        {
            return Equals(obj as UserDTO);
        }

        public bool Equals(UserDTO? other)
        {
            return other is not null &&
                   ID == other.ID &&
                   FirstName == other.FirstName &&
                   LastName == other.LastName &&
                   Email == other.Email &&
                   IsActive == other.IsActive &&
                   CreatedAt == other.CreatedAt &&
                   LastUpdate == other.LastUpdate &&
                   EqualityComparer<List<string>>.Default.Equals(Roles, other.Roles);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(ID, FirstName, LastName, Email, IsActive, CreatedAt, LastUpdate, Roles);
        }

        public static bool operator ==(UserDTO? left, UserDTO? right)
        {
            return EqualityComparer<UserDTO>.Default.Equals(left, right);
        }

        public static bool operator !=(UserDTO? left, UserDTO? right)
        {
            return !(left == right);
        }
    }
}
