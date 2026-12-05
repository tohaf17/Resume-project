using System;
using System.Collections.Generic;
using System.Text;

namespace ResumeMaker.Domain.Enums
{
    public enum AccountDeletionStatus
    {
        DeletionScheduled = 0,
        InProgress = 1,
        Completed = 2,
        Failed = 3
    }
}