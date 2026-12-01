using Application.DTOs.Company;
using Application.Interfaces.Company;
using Infrastructure;
using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Domain.Entities;
using Infrastructure.Data;

namespace Application.Services.CompanyService
{
    public class CompanyService : ICompanyService
    {
        private readonly ApplicationDbContext _context;

        public CompanyService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<CompanyDto>> GetAllAsync()
        {
            try
            {
            return await _context.Companies
                .Include(x => x.Country)
                .Include(x => x.State)
                .Include(x => x.City)
                .Select(x => new CompanyDto
                {
                    Id = x.Id,
                    Name = x.Name,
                    Code = x.Code,
                    GSTNumber = x.GSTNumber,
                    PANNumber = x.PANNumber,
                    CINNumber = x.CINNumber,
                    Email = x.Email,
                    Phone = x.Phone,
                    AlternatePhone = x.AlternatePhone,
                    Address = x.Address,
                    Pincode = x.Pincode,
                    OwnershipType = x.OwnershipType,
                    BusinessCategory = x.BusinessCategory,

                    TenantId = x.TenantId,

                    CountryId = x.CountryId,
                    CountryName = x.Country.Name,

                    StateId = x.StateId,
                    StateName = x.State.Name,

                    CityId = x.CityId,
                    CityName = x.City.Name,

                    IncorporationDate = x.IncorporationDate,
                    Logo = x.Logo,
                    WebsiteUrl = x.WebsiteUrl,

                    CreatedBy = x.CreatedBy,
                    CreatedOn = x.CreatedOn,
                    IsActive = x.IsActive,
                    BranchCount = _context.Branches.Count(b => b.CompanyId == x.Id),
                    EmployeeCount = _context.Employees.Count(e => e.CompanyId == x.Id),
                    ModifiedOn = x.ModifiedOn,
                    ModifiedBy = x.ModifiedBy
                })
                .ToListAsync();
            }
            catch (Exception)
            {
                return new List<CompanyDto>();
            }
        }

        public async Task<CompanyDto?> GetByIdAsync(string id)
        {
            try
            {
            var result = await _context.Companies
                .Where(x => x.Id == id)
                .Select(x => new CompanyDto
                {
                    Id = x.Id,
                    Name = x.Name,
                    Code = x.Code,
                    GSTNumber = x.GSTNumber,
                    PANNumber = x.PANNumber,
                    CINNumber = x.CINNumber,
                    Email = x.Email,
                    Phone = x.Phone,
                    AlternatePhone = x.AlternatePhone,
                    Address = x.Address,
                    Pincode = x.Pincode,
                    OwnershipType = x.OwnershipType,
                    BusinessCategory = x.BusinessCategory,
                    TenantId = x.TenantId,

                    CountryId = x.CountryId,
                    CountryName = x.Country.Name,
                    StateId = x.StateId,
                    StateName = x.State.Name,
                    CityId = x.CityId,
                    CityName = x.City.Name,

                    IncorporationDate = x.IncorporationDate,
                    Logo = x.Logo,
                    WebsiteUrl = x.WebsiteUrl,

                    CreatedBy = x.CreatedBy,
                    CreatedOn = x.CreatedOn,
                    IsActive = x.IsActive,
                    BranchCount = _context.Branches.Count(b => b.CompanyId == x.Id),
                    EmployeeCount = _context.Employees.Count(e => e.CompanyId == x.Id),
                    Branches = _context.Branches.Where(b => b.CompanyId == x.Id).OrderBy(b => b.Name)
                        .Select(b => new BranchDto
                        {
                            Id = b.Id, Name = b.Name, Code = b.Code, CompanyId = b.CompanyId,
                            Phone = b.Phone, Email = b.Email, Address = b.Address,
                            CityName = b.City.Name, StateName = b.State.Name,
                            GSTNumber = b.GSTNumber, IsHeadOffice = b.IsHeadOffice
                        }).ToList(),
                    ModifiedOn = x.ModifiedOn,
                    ModifiedBy = x.ModifiedBy
                })
                .FirstOrDefaultAsync();

            if (result != null)
            {
                result.CreatedByName = await UserDisplayNameAsync(result.CreatedBy);
                result.ModifiedByName = await UserDisplayNameAsync(result.ModifiedBy);
            }

            return result;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Employee name when the user is linked to one, otherwise the username.
        // Non-user values such as "System" are returned unchanged.
        private async Task<string?> UserDisplayNameAsync(string? userId)
        {
            if (string.IsNullOrWhiteSpace(userId)) return null;

            var u = await _context.Users
                .Where(x => x.Id == userId)
                .Select(x => new
                {
                    x.Username,
                    First = x.Employee != null ? x.Employee.FirstName : null,
                    Last = x.Employee != null ? x.Employee.LastName : null
                })
                .FirstOrDefaultAsync();

            if (u == null) return userId;

            var full = $"{u.First} {u.Last}".Trim();
            return string.IsNullOrEmpty(full) ? u.Username : full;
        }

        public async Task<CompanyDto> CreateAsync(CompanyDto dto)
        {
            try
            {
            var entity = new Company
            {
                Id=IDManager.GetNewId(new Company()),
                Name = dto.Name,
                Code = dto.Code,
                GSTNumber = dto.GSTNumber,
                PANNumber = dto.PANNumber,
                CINNumber = dto.CINNumber,
                Email = dto.Email,
                Phone = dto.Phone,
                AlternatePhone = dto.AlternatePhone,
                Address = dto.Address,
                Pincode = dto.Pincode,
                OwnershipType = dto.OwnershipType,
                BusinessCategory = dto.BusinessCategory,
                TenantId = dto.TenantId,

                CountryId = dto.CountryId,
                StateId = dto.StateId,
                CityId = dto.CityId,

                IncorporationDate = dto.IncorporationDate,
                Logo = dto.Logo,
                WebsiteUrl = dto.WebsiteUrl,

                CreatedBy = dto.CreatedBy,
                CreatedOn = DateTime.UtcNow
            };

            _context.Companies.Add(entity);

            await _context.SaveChangesAsync();

            dto.Id = entity.Id;

            return dto;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<CompanyDto?> UpdateAsync(string id, CompanyDto dto)
        {
            try
            {
            var entity = await _context.Companies
                .FirstOrDefaultAsync(x => x.Id == id);

            if (entity == null)
                return null;

            entity.Name = dto.Name;
            entity.Code = dto.Code;
            entity.GSTNumber = dto.GSTNumber;
            entity.PANNumber = dto.PANNumber;
            entity.CINNumber = dto.CINNumber;
            entity.Email = dto.Email;
            entity.Phone = dto.Phone;
            entity.AlternatePhone = dto.AlternatePhone;
            entity.Address = dto.Address;
            entity.Pincode = dto.Pincode;
            entity.OwnershipType = dto.OwnershipType;
            entity.BusinessCategory = dto.BusinessCategory;

            entity.CountryId = dto.CountryId;
            entity.StateId = dto.StateId;
            entity.CityId = dto.CityId;

            entity.IncorporationDate = dto.IncorporationDate;
            entity.Logo = dto.Logo;
            entity.WebsiteUrl = dto.WebsiteUrl;

            entity.ModifiedOn = DateTime.UtcNow;
            entity.ModifiedBy = dto.ModifiedBy;

            await _context.SaveChangesAsync();

            return dto;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<bool> DeleteAsync(string id)
        {
            try
            {
            var entity = await _context.Companies
                .FirstOrDefaultAsync(x => x.Id == id);

            if (entity == null)
                return false;

            _context.Companies.Remove(entity);

            await _context.SaveChangesAsync();

            return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
        public async Task<bool> SetStatusAsync(string id, bool isActive, string? userId)
        {
            var entity = await _context.Companies.FirstOrDefaultAsync(x => x.Id == id);
            if (entity == null) return false;
            entity.IsActive = isActive;
            entity.ModifiedOn = DateTime.UtcNow;
            entity.ModifiedBy = userId;
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<string?> GetDeleteBlockReasonAsync(string id)
        {
            var branches = await _context.Branches.CountAsync(b => b.CompanyId == id);
            if (branches > 0)
                return $"This company has {branches} active branch(es). Delete or move the branches first.";
            var employees = await _context.Employees.CountAsync(e => e.CompanyId == id);
            if (employees > 0)
                return $"This company has {employees} active employee(s). Reassign them first.";
            return null;
        }
    }
}
