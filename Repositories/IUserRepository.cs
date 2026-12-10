using SimpleAuctions.DTOs;
using SimpleAuctions.Models;

namespace SimpleAuctions.Repositories;

public interface IUserRepository
{
    Task<User?> GetByEmail(string email);
    Task<User?> GetById(int id);
    Task<User> Create(string email, string passwordHash);
    Task<bool> SetAdminAsync(int id, bool isAdmin);
    Task IncrementFailedLoginAttemptsAsync(int id);
    Task<bool> ResetFailedLoginAttemptsAsync(int id);
    Task<bool> BlockUserAsync(int userId, int adminId, string reason);
    Task<bool> UnblockUserAsync(int userId, int adminId);
    Task<List<AdminUserResponseDto>> GetAllUsersAsync();
}
