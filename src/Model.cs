using System;

namespace Reminder
{
    public enum Priority { Low, Normal, High }

    public sealed class TaskItem
    {
        public Guid Id { get; set; }
        public string Title { get; set; }
        public DateTime DueUtc { get; set; }
        public Priority Priority { get; set; }
        public DateTime? CompletedUtc { get; set; }

        public TaskItem With(string title, DateTime due, Priority priority, DateTime? completed)
        {
            return new TaskItem { Id = Id, Title = title, DueUtc = due, Priority = priority, CompletedUtc = completed };
        }

        public static string PriorityText(Priority value)
        {
            if (value == Priority.High) return "Alta";
            if (value == Priority.Low) return "Baixa";
            return "Normal";
        }
    }
}
