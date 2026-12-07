using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Common.Exceptions;
using Charbagh.Application.UserBranches.Common;
using MediatR;

namespace Charbagh.Application.UserBranches.Activate
{
    public sealed class ActivateUserBranchHandler : IRequestHandler<ActivateUserBranchCommand, UserBranchDto>
    {
        private readonly IUserBranchRepository _repository;
        private readonly ICurrentBranch _currentBranch;
        private readonly IUnitOfWork _unitOfWork;

        public ActivateUserBranchHandler(
            IUnitOfWork unitOfWork,
            IUserBranchRepository repository,
            ICurrentBranch currentBranch)
        {
            _repository = repository;
            _currentBranch = currentBranch;
            _unitOfWork = unitOfWork;
        }

        public async Task<UserBranchDto> Handle(
            ActivateUserBranchCommand request,
            CancellationToken cancellationToken)
        {
            var userBranch = await _repository.GetByIdAsync(request.Id, cancellationToken);
            if (userBranch is null)
                throw new UserBranchNotFoundException(request.Id);

            if (!_currentBranch.HasBranch || userBranch.BranchId != _currentBranch.BranchId)
                throw new InvalidOperationException("عضویت متعلق به شعبه فعال نیست.");

            userBranch.Activate();

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return userBranch.ToDto();
        }
    }
}