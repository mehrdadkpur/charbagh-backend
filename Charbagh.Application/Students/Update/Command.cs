
using Charbagh.Application.Students.Common;
using MediatR;

namespace Charbagh.Application.Students.Update
{
    public sealed record UpdateStudentCommand(
        Guid UserId , 
        DateOnly RegistrationDate , 
        StudentStatus Status , 
        Guid Id , 
        string Notes 
        ) : IRequest<StudentDto>;
}
