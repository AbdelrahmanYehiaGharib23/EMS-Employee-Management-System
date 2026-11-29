using EMS.BLL.Models.Dto.LeaveDto;
using EMS.BLL.Services.EmployeeServices;
using EMS.BLL.Services.LeaveServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace EMS.PL.Controllers
{
    [Authorize]
    public class LeaveController : Controller
    {
        private readonly ILeaveRequestService _leaveService;
        private readonly IEmployeeService _employeeService;
        private readonly ILogger<LeaveController> _logger;

        public LeaveController(
            ILeaveRequestService leaveService,
            IEmployeeService employeeService,
            ILogger<LeaveController> logger)
        {
            _leaveService = leaveService;
            _employeeService = employeeService;
            _logger = logger;
        }

        [HttpGet]
        public async System.Threading.Tasks.Task<IActionResult> Index()
        {
            var employee = await GetCurrentEmployeeAsync();
            if (employee is null)
                return NotFound("No employee record is linked to this account.");

            var list = await _leaveService.GetRequestsForEmployeeAsync(employee.Id);
            return View(list);
        }

        [HttpGet]
        public async System.Threading.Tasks.Task<IActionResult> Create()
        {
            var employee = await GetCurrentEmployeeAsync();
            if (employee is null)
                return NotFound("No employee record is linked to this account.");

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async System.Threading.Tasks.Task<IActionResult> Create(CreateLeaveRequestDto dto)
        {
            var employee = await GetCurrentEmployeeAsync();
            if (employee is null)
                return NotFound("No employee record is linked to this account.");

            // The employee identifier is always taken from the authenticated account.
            dto.EmployeeId = employee.Id;
            if (dto.StartDate == default || dto.EndDate == default || dto.StartDate.Date > dto.EndDate.Date)
                ModelState.AddModelError(nameof(dto.EndDate), "The leave end date must be on or after the start date.");

            if (!ModelState.IsValid) return View(dto);
            try
            {
                var res = await _leaveService.CreateLeaveRequestAsync(dto);
                if (res > 0) return RedirectToAction("Index", new { employeeId = dto.EmployeeId });
                ModelState.AddModelError(string.Empty, "Unable to create leave request.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to create leave request for employee {EmployeeId}", employee.Id);
                ModelState.AddModelError(string.Empty, "Unable to create the leave request. Please try again.");
            }
            return View(dto);
        }

        [Authorize(Roles = "Admin,HR")]
        [HttpGet]
        public async System.Threading.Tasks.Task<IActionResult> Approvals()
        {
            var list = await _leaveService.GetPendingRequestsAsync();
            return View(list);
        }

        [Authorize(Roles = "Admin,HR")]
        [HttpGet]
        public async System.Threading.Tasks.Task<IActionResult> GetPendingRequestsJson()
        {
            try
            {
                var list = await _leaveService.GetPendingRequestsAsync();
                return Json(list);
            }
            catch (Exception ex)
            {
                // Log server side and return diagnostic information for developer debugging
                _logger.LogError(ex, "Failed to load pending leave requests for JSON endpoint.");
                Response.StatusCode = 500;
                return Json(new { error = "Failed to load pending requests" });
            }
        }

        [Authorize(Roles = "Admin,HR")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async System.Threading.Tasks.Task<IActionResult> Approve(int id)
        {
            var approver = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name;
            if (string.IsNullOrWhiteSpace(approver)) return Unauthorized();

            var ok = await _leaveService.ApproveRequestAsync(id, approver);
            if (ok) return RedirectToAction("Approvals");
            return BadRequest();
        }

        [Authorize(Roles = "Admin,HR")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async System.Threading.Tasks.Task<IActionResult> Reject(int id)
        {
            var approver = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name;
            if (string.IsNullOrWhiteSpace(approver)) return Unauthorized();

            var ok = await _leaveService.RejectRequestAsync(id, approver);
            if (ok) return RedirectToAction("Approvals");
            return BadRequest();
        }

        private async Task<EMS.BLL.Models.Dto.EmployeeDto.EmployeeDetailsDto?> GetCurrentEmployeeAsync()
        {
            var email = User.FindFirstValue(ClaimTypes.Email);
            if (string.IsNullOrWhiteSpace(email))
                return null;

            return await _employeeService.GetEmployeeByEmailAsync(email);
        }
    }
}
