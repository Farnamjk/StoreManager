using System.ComponentModel.DataAnnotations;

namespace StoreManager.Application.DTOs;

public record CategoryReadDto(int Id, string Name, string Description, int ProductCount);

public record CreateCategoryDto(
    [Required, StringLength(80)] string Name,
    [StringLength(500)] string Description);

public record UpdateCategoryDto(
    [Required, StringLength(80)] string Name,
    [StringLength(500)] string Description);
