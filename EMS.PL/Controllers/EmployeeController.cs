using EMS.BLL.Models.Dto.EmployeeDto;
using EMS.BLL.Services.EmployeeServices;
using EMS.DAL.Contracts.UnitOfWork;
using EMS.DAL.Entities.IdentityModel;
using EMS.PL.ViewModels.Employee;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace EMS.PL.Controllers
{
    public class EmployeeController : Controller
    {
        private readonly IEmployeeService _employeeService;
        private readonly ILogger<EmployeeController> _logger;
        private readonly IWebHostEnvironment _environment;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUnitOfWork _unitOfWork;

        public EmployeeController(
            IEmployeeService employeeService,
            ILogger<EmployeeController> logger,
            IWebHostEnvironment environment,
            UserManager<ApplicationUser> userManager,
            IUnitOfWork unitOfWork)
        {
            _employeeService = employeeService;
            _logger = logger;
            _environment = environment;
            _userManager = userManager;
            _unitOfWork = unitOfWork;
        }

        [HttpGet]
        [Authorize(Roles = "Admin,HR")]
        public async Task<IActionResult> Index(string? employeeSearchByName)
        {
            var employees = await _employeeService.GetEmployeesAsync(employeeSearchByName);
            return View(employees);
        }

        [HttpGet]
        [Authorize(Roles = "Admin,HR")]
        public async Task<IActionResult> Create(string? email = null)
        {
            var model = new EmployeeViewModel { HiringTime = DateOnly.FromDateTime(DateTime.UtcNow) };
            
            if (!string.IsNullOrEmpty(email))
            {
                model.Email = email;
                try
                {
                    var appUser = await _userManager.FindByEmailAsync(email);
                    if (appUser != null)
                    {
                        model.Name = string.IsNullOrEmpty(appUser.FirstName) ? appUser.UserName :
                            (appUser.FirstName + (string.IsNullOrEmpty(appUser.LastName) ? "" : " " + appUser.LastName));
                        model.PhoneNumber = appUser.PhoneNumber;
                    }
                }
                catch { }
            }
            
            return View(model);
        }

        [HttpPost]
        [Authorize(Roles = "Admin,HR")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(EmployeeViewModel employeeViewModel)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    if (!string.IsNullOrEmpty(employeeViewModel.Email))
                    {
                        var existing = await _employeeService.GetEmployeeByEmailAsync(employeeViewModel.Email);
                        if (existing != null)
                        {
                            ModelState.AddModelError(string.Empty, "An employee record already exists for this email");
                            return View(employeeViewModel);
                        }
                    }

                    var employeeDto = new CreateEmployeeDto()
                    {
                        Name = employeeViewModel.Name,
                        Email = employeeViewModel.Email,
                        PhoneNumber = employeeViewModel.PhoneNumber,
                        Age = employeeViewModel.Age,
                        Address = employeeViewModel.Address,
                        Salary = employeeViewModel.Salary,
                        IsMarred = employeeViewModel.IsMarred,
                        HiringTime = employeeViewModel.HiringTime,
                        Gender = employeeViewModel.Gender,
                        EmployeeType = employeeViewModel.EmployeeType,
                        DepartmentId = employeeViewModel.DepartmentId,
                        Image = employeeViewModel.Image,
                    };

                    int result = await _employeeService.CreateEmployeeAsync(employeeDto);
                    if (result > 0)
                    {
                        try
                        {
                            var req = _unitOfWork.EmployeeProfileRequestRepository.GetAll()
                                .FirstOrDefault(r => r.Email == employeeViewModel.Email && (r.Status == "Pending" || r.Status == "Approved"));
                            if (req != null)
                            {
                                req.Status = "Completed";
                                _unitOfWork.EmployeeProfileRequestRepository.Update(req);
                                await _unitOfWork.CompleteAsync();
                            }
                        }
                        catch { }

                        return RedirectToAction(nameof(Index));
                    }

                    ModelState.AddModelError(string.Empty, "Failed to create employee");
                }
                catch (Exception ex)
                {
                    if (_environment.IsDevelopment())
                        ModelState.AddModelError(string.Empty, ex.Message);
                    else
                        _logger.LogError(ex.Message);
                }
            }

            return View(employeeViewModel);
        }

        [HttpGet]
        [Authorize(Roles = "Admin,HR")]
        public async System.Threading.Tasks.Task<IActionResult> Details(int? id)
        {
            if (!id.HasValue) return BadRequest();
            var employee = await _employeeService.GetEmployeeByIdAsync(id.Value);
            if (employee is null) return NotFound();
            return View(employee);
        }

        [HttpGet]
        [Authorize(Roles = "Admin,HR")]
        public async System.Threading.Tasks.Task<IActionResult> Edit(int? id)
        {
            if (!id.HasValue) return BadRequest();
            var employee = await _employeeService.GetEmployeeByIdAsync(id.Value);
            if (employee is null) return NotFound();

            var viewModel = new EmployeeViewModel
            {
                Id = employee.Id,
                Name = employee.Name,
                Email = employee.Email,
                PhoneNumber = employee.PhoneNumber,
                Age = employee.Age,
                Address = employee.Address,
                Salary = employee.Salary,
                IsMarred = employee.IsMarred,
                HiringTime = employee.HiringTime,
                Gender = Enum.Parse<EMS.DAL.Entities.Shared.Enums.Gender>(employee.Gender ?? nameof(EMS.DAL.Entities.Shared.Enums.Gender.male)),
                EmployeeType = Enum.Parse<EMS.DAL.Entities.EmployeeEntity.EmployeeType>(employee.EmployeeType ?? nameof(EMS.DAL.Entities.EmployeeEntity.EmployeeType.FullTime)),
                DepartmentId = employee.DepartmentId
            };
            return View(viewModel);
        }

        [HttpPost]
        [Authorize(Roles = "Admin,HR")]
        [ValidateAntiForgeryToken]
        public async System.Threading.Tasks.Task<IActionResult> Edit(int id, EmployeeViewModel viewModel)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    var updateDto = new UpdateEmployeeDto
                    {
                        Id = id,
                        Name = viewModel.Name,
                        Email = viewModel.Email,
                        PhoneNumber = viewModel.PhoneNumber,
                        Age = viewModel.Age,
                        Address = viewModel.Address,
                        Salary = viewModel.Salary,
                        IsMarred = viewModel.IsMarred,
                        HiringTime = viewModel.HiringTime,
                        Gender = viewModel.Gender,
                        EmployeeType = viewModel.EmployeeType,
                        DepartmentId = viewModel.DepartmentId,
                        Image = viewModel.Image
                    };

                    if (viewModel.Image is not null)
                    {
                        var result = await _employeeService.UpdateEmployeeAsync(updateDto);
                        if (result > 0) return RedirectToAction(nameof(Index));
                    }
                    else
                    {
                        var result = await _employeeService.UpdateEmployeeAsync(updateDto);
                        if (result > 0) return RedirectToAction(nameof(Index));
                    }

                    ModelState.AddModelError(string.Empty, "Failed to update employee");
                }
                catch (Exception ex)
                {
                    if (_environment.IsDevelopment())
                        ModelState.AddModelError(string.Empty, ex.Message);
                    else
                        _logger.LogError(ex.Message);
                }
            }

            return View(viewModel);
        }

        [HttpGet]
        [Authorize(Roles = "Admin,HR")]
        public async Task<IActionResult> Delete(int? id)
        {
            if (!id.HasValue) return BadRequest();
            var employee = await _employeeService.GetEmployeeByIdAsync(id.Value);
            if (employee is null) return NotFound();
            return View(employee);
        }

        [HttpPost, ActionName("Delete")]
        [Authorize(Roles = "Admin,HR")]
        [ValidateAntiForgeryToken]
        public async System.Threading.Tasks.Task<IActionResult> DeleteConfirmed(int id)
        {
            if (id == 0) return BadRequest();

            try
            {
                bool deleted = await _employeeService.DeleteEmployeeAsync(id);
                if (deleted)
                {
                    _logger.LogInformation($"Employee deleted: ID={id}");
                    return RedirectToAction(nameof(Index));
                }

                ModelState.AddModelError(string.Empty, "Failed to delete employee");
                var employee = await _employeeService.GetEmployeeByIdAsync(id);
                return View(employee);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting employee");
                return View("ErrorView", ex);
            }
        }
    }
}
