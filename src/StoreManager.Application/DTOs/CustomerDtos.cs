using System.ComponentModel.DataAnnotations;

namespace StoreManager.Application.DTOs;

public record CustomerReadDto(int Id, string FullName, string Email, string Phone, DateTime CreatedAt);

public record CreateCustomerDto(
    [Required, StringLength(120)] string FullName,
    [Required, EmailAddress, StringLength(150)] string Email,
    [Phone, StringLength(30)] string Phone);

public record UpdateCustomerDto(
    [Required, StringLength(120)] string FullName,
    [Required, EmailAddress, StringLength(150)] string Email,
    [Phone, StringLength(30)] string Phone);
