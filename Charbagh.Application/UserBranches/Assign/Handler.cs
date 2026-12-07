using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Common.Exceptions;
using Charbagh.Application.UserBranches.Common;
using Charbagh.Domain.Entities.Identity;
using MediatR;

namespace Charbagh.Application.UserBranches.Assign
{
    public sealed class AssignUserToBranchHandler : IRequestHandler<AssignUserToBranchCommand, UserBranchDto>
    {
        private readonly IUserBranchRepository _userBranchRepository;
        private readonly IUserRepository _userRepository;
        private readonly IBranchRepository _branchRepository;
        private readonly ICurrentUser _currentUser;
        private readonly ICurrentBranch _currentBranch;
        private readonly IUnitOfWork _unitOfWork;

        public AssignUserToBranchHandler(
            IUserBranchRepository userBranchRepository,
            IUserRepository userRepository,
            IBranchRepository branchRepository,
            ICurrentUser currentUser,
            ICurrentBranch currentBranch,
            IUnitOfWork unitOfWork)
        {
            _userBranchRepository = userBranchRepository;
            _userRepository = userRepository;
            _branchRepository = branchRepository;
            _currentUser = currentUser;
            _currentBranch = currentBranch;
            _unitOfWork = unitOfWork;
        }

        public async Task<UserBranchDto> Handle(
            AssignUserToBranchCommand request,
            CancellationToken cancellationToken)
        {
            if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
                throw new UnauthorizedAccessException("هویت کاربر ثبت‌کننده قابل تشخیص نیست.");

            if (!_currentBranch.HasBranch || request.BranchId != _currentBranch.BranchId)
                throw new InvalidOperationException("عضویت فقط برای شعبه فعال کاربر قابل مدیریت است.");

            var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
            if (user is null)
                throw new UserNotFoundException(request.UserId);

            if (user.Status != UserStatus.Active)
                throw new InvalidOperationException("فقط کاربران دارای حساب فعال را می‌توان به شعبه افزود.");

            var branch = await _branchRepository.GetByIdAsync(request.BranchId, cancellationToken);
            if (branch is null)
                throw new BranchNotFoundException(request.BranchId);

            if (!branch.IsActive)
                throw new InvalidOperationException("امکان افزودن کاربر به شعبه غیرفعال وجود ندارد.");

            var membership = await _userBranchRepository.GetDefaultAsync(
                request.UserId,
                request.BranchId,
                cancellationToken);

            var currentDefault = await _userBranchRepository.GetDefaultByUserIdAsync(
                request.UserId,
                cancellationToken);

            if (membership is not null && membership.IsActive)
                throw new DuplicateUserBranchException(request.UserId, request.BranchId);

            if (request.IsDefault)
                currentDefault?.RemoveFromDefault();

            if (membership is null)
            {
                membership = UserBranch.Create(
                    request.UserId,
                    request.BranchId,
                    _currentUser.UserId);

                await _userBranchRepository.AddAsync(membership, cancellationToken);
            }
            else
            {
                membership.Activate();
            }

            if (request.IsDefault || currentDefault is null)
                membership.SetAsDefault();

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return membership.ToDto();
        }
    }
}