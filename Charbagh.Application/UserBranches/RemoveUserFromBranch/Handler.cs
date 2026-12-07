using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Common.Exceptions;
using Charbagh.Application.UserBranches.Common;
using MediatR;

namespace Charbagh.Application.UserBranches.RemoveUserFromBranch
{
    public sealed class RemoveUserFromBranchHandler : IRequestHandler<RemoveUserFromBranchCommand, UserBranchDto>
    {
        private readonly IUserBranchRepository _repository;
        private readonly ICurrentBranch _currentBranch;
        private readonly IUnitOfWork _unitOfWork;

        public RemoveUserFromBranchHandler(
            IUnitOfWork unitOfWork,
            IUserBranchRepository repository,
            ICurrentBranch currentBranch)
        {
            _repository = repository;
            _currentBranch = currentBranch;
            _unitOfWork = unitOfWork;
        }

        public async Task<UserBranchDto> Handle(
            RemoveUserFromBranchCommand request,
            CancellationToken cancellationToken)
        {
            var userBranch = await _repository.GetByIdAsync(request.Id, cancellationToken);
            if (userBranch is null)
                throw new UserBranchNotFoundException(request.Id);

            if (!_currentBranch.HasBranch || userBranch.BranchId != _currentBranch.BranchId)
                throw new InvalidOperationException("عضویت متعلق به شعبه فعال نیست.");

            var wasDefault = userBranch.IsDefault;
            userBranch.Deactivate();

            foreach (var roleAssignment in userBranch.UserBranchRoles)
                roleAssignment.Deactivate();

            if (wasDefault)
            {
                var replacement = await _repository.GetFirstActiveByUserIdAsync(
                    userBranch.UserId,
                    userBranch.Id,
                    cancellationToken);
                replacement?.SetAsDefault();
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return userBranch.ToDto();
        }
    }
}