using System.Collections.Generic;
using System.Linq;
using System.Data;
using ASUIPP.Core.Models;
using Dapper;

namespace ASUIPP.Core.Data.Repositories
{
    public class AcademicPeriodRepository
    {
        private readonly DatabaseContext _context;

        public AcademicPeriodRepository(DatabaseContext context)
        {
            _context = context;
        }

        public List<AcademicPeriod> GetAll()
        {
            var db = _context.GetConnection();
            return db.Query<AcademicPeriod>(
                "SELECT * FROM AcademicPeriods ORDER BY YearStart DESC, Semester DESC").ToList();
        }

        public AcademicPeriod GetById(int periodId)
        {
            var db = _context.GetConnection();
            return db.QueryFirstOrDefault<AcademicPeriod>(
                "SELECT * FROM AcademicPeriods WHERE PeriodId = @PeriodId",
                new { PeriodId = periodId });
        }

        public AcademicPeriod GetOrCreate(int yearStart, int semester, IDbTransaction transaction = null)
        {
            var db = _context.GetConnection();
            var parameters = new { YearStart = yearStart, Semester = semester };
            const string select = "SELECT * FROM AcademicPeriods WHERE YearStart = @YearStart AND Semester = @Semester";
            var period = db.QueryFirstOrDefault<AcademicPeriod>(select, parameters, transaction);
            if (period != null) return period;

            db.Execute(
                "INSERT INTO AcademicPeriods (YearStart, Semester) VALUES (@YearStart, @Semester) ON CONFLICT(YearStart, Semester) DO NOTHING",
                parameters, transaction);

            return db.QuerySingle<AcademicPeriod>(select, parameters, transaction);
        }
    }
}
