namespace HrAssistant.Domain;

public enum Role { Admin, HrManager, Employee }

public enum EmploymentStatus { Active, OnLeave, Terminated }

public enum DocumentCategory { Handbook, AnnualLeave, SickLeave, Attendance, RemoteWork, Benefits, CompanyRules, Confidential, Other }

public enum ConfidentialityLevel { Public, Internal, Confidential }

public enum DocumentStatus { Pending, Processing, Ready, Failed }

public enum LeaveType { Annual, Sick, Unpaid }

public enum LeaveStatus { Pending, Approved, Rejected, Cancelled }

public enum LeaveAuditAction { Created, Approved, Rejected, Cancelled }

public enum PendingActionStatus { Pending, Confirmed, Cancelled, Expired }

/// <summary>Stored lower-case ("user" | "assistant" | "tool") to match the OpenAI message roles.</summary>
public enum ChatRole { user, assistant, tool }
