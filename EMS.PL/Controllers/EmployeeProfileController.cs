using EMS.BLL.Models.Dto.EmployeeDto;
using EMS.BLL.Services.EmployeeServices;
using EMS.BLL.Services.Notification;
using EMS.DAL.Contracts.UnitOfWork;
using EMS.DAL.Entities.EmployeeEntity;
using EMS.DAL.Entities.IdentityModel;
using EMS.DAL.Entities.Requests;
using EMS.DAL.Entities.Shared.Enums;
using EMS.PL.ViewModels.Employee;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace EMS.PL.Controllers;

[Route("Employee/[action]")]
public class EmployeeProfileController : Controller
{
    private readonly IEmployeeService _employeeService;
    private readonly ILogger<EmployeeProfileController> _logger;
    private readonly IUnitOfWork _unitOfWork;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly INotificationService _notificationService;

    public EmployeeProfileController(
        IEmployeeService employeeService,
        ILogger<EmployeeProfileController> logger,
        IUnitOfWork unitOfWork,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        INotificationService notificationService)
    {
        _employeeService = employeeService;
        _logger = logger;
        _unitOfWork = unitOfWork;
        _userManager = userManager;
        _roleManager = roleManager;
        _notificationService = notificationService;
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Profile()
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email))
            return Challenge();

        try
        {
            var employee = await _employeeService.GetEmployeeByEmailAsync(email);
            if (employee is null)
                return View("~/Views/Employee/NoEmployeeRecord.cshtml");

            var dashboard = await _employeeService.GetEmployeeDashboardAsync(employee.Id);
            var model = new EmployeeProfileViewModel
            {
                Employee = employee,
                Dashboard = dashboard,
                CompanyLocationName = (await _unitOfWork.CompanyLocationRepository.GetAllAsync())
                    .FirstOrDefault()?.Name
            };

            return View("~/Views/Employee/Profile.cshtml", model);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading employee profile");
            return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestEmployeeRecord()
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        var name = User.Identity?.Name ?? email;
        if (string.IsNullOrWhiteSpace(email))
        {
            TempData["ErrorMessage"] = "Unable to determine your email. Please re-login.";
            return View("~/Views/Employee/NoEmployeeRecord.cshtml");
        }

        try
        {
            var request = new EmployeeProfileRequest
            {
                Name = name ?? string.Empty,
                Email = email,
                Message = "Requested via UI",
                Status = "Pending",
                CreatedAt = DateTime.UtcNow
            };

            _unitOfWork.EmployeeProfileRequestRepository.Add(request);
            await _unitOfWork.CompleteAsync();

            try
            {
                var payload = new
                {
                    RequestType = "EmployeeProfile",
                    Name = name,
                    Email = email,
                    RequestedAtUtc = request.CreatedAt
                };
                await _notificationService.NotifyRoleAsync(
                    "HR",
                    "Employee Profile Request",
                    $"{name} ({email}) has requested an employee profile.",
                    payload);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "SignalR notification failed for employee profile request");
            }

            TempData["SuccessMessage"] = "Your request has been submitted to HR.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save employee profile request for {Email}", email);
            TempData["ErrorMessage"] = "Unable to submit your request. Please try again.";
        }

        return View("~/Views/Employee/NoEmployeeRecord.cshtml");
    }

    [HttpPost]
    [Authorize(Roles = "Admin,HR")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectEmployeeRequest(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return BadRequest();

        try
        {
            var request = (await _unitOfWork.EmployeeProfileRequestRepository.GetAllAsync())
                .FirstOrDefault(r => r.Email == email && r.Status == "Pending");
            if (request is null)
                return NotFound(new { success = false, message = "No pending request found" });

            request.Status = "Rejected";
            _unitOfWork.EmployeeProfileRequestRepository.Update(request);
            await _unitOfWork.CompleteAsync();

            var payload = new { Action = "ProfileRejected", Email = email };
            await _notificationService.NotifyUserAsync(
                email,
                "Profile Request Rejected",
                "Your profile request was rejected.",
                payload);

            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error rejecting employee request for {Email}", email);
            return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }

    [HttpPost]
    [Authorize(Roles = "Admin,HR")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveEmployeeRequest(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return BadRequest(new { success = false, message = "Email is required" });

        if (await _userManager.GetUserAsync(User) is null)
            return Forbid();

        try
        {
            var request = (await _unitOfWork.EmployeeProfileRequestRepository.GetAllAsync())
                .FirstOrDefault(r => r.Email == email && r.Status == "Pending");
            if (request is null)
                return NotFound(new { success = false, message = "No pending request found" });

            var targetUser = await _userManager.FindByEmailAsync(email);
            var createDto = new CreateEmployeeDto
            {
                Name = !string.IsNullOrWhiteSpace(request.Name) ? request.Name : targetUser?.UserName ?? email,
                Email = email,
                PhoneNumber = request.PhoneNumber ?? targetUser?.PhoneNumber,
                Age = request.Age,
                Address = request.Address ?? string.Empty,
                HiringTime = request.HiringTime.HasValue
                    ? DateOnly.FromDateTime(request.HiringTime.Value)
                    : DateOnly.FromDateTime(DateTime.UtcNow),
                Salary = request.Salary ?? 0m,
                IsMarred = request.IsMarred,
                DepartmentId = request.DepartmentId,
                ImageName = request.ImageName,
                Gender = Enum.TryParse(request.Gender, true, out Gender gender) ? gender : Gender.male,
                EmployeeType = Enum.TryParse(request.EmployeeType, true, out EmployeeType employeeType)
                    ? employeeType
                    : EmployeeType.FullTime
            };

            var createdId = await _employeeService.CreateEmployeeAsync(createDto);
            request.Status = createdId > 0 ? "Completed" : "Approved";
            _unitOfWork.EmployeeProfileRequestRepository.Update(request);
            await _unitOfWork.CompleteAsync();

            if (targetUser is not null && createdId > 0)
            {
                const string roleName = "Employee";
                if (!await _roleManager.RoleExistsAsync(roleName))
                    await _roleManager.CreateAsync(new IdentityRole(roleName));

                if (!await _userManager.IsInRoleAsync(targetUser, roleName))
                    await _userManager.AddToRoleAsync(targetUser, roleName);
            }

            await _notificationService.NotifyUserAsync(
                email,
                "Profile Approved",
                "Your employee profile has been created.",
                new { Action = "ProfileApproved", EmployeeId = createdId, Email = email });

            return Ok(new
            {
                success = true,
                created = createdId > 0,
                employeeId = createdId,
                message = "Request processed successfully"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error approving employee request for {Email}", email);
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { success = false, message = "Internal server error" });
        }
    }
}
