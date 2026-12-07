namespace Aban360.Common.Db.Dapper
{
    public static class PreviousMeterReadingSql
    {
        public const string ValidReturnCauses = @"Select Id
                    From [Db70].dbo.BillReturnCause
                    Where 
                        RemoveDateTime IS NULL AND
                        IsLastMeterValid = 1";

        public static string GetPreviousMeterDateAndNumberQuery(string dbName)
        {
            return $@"With Cte As(
                        Select 
							b.id,
                            b.radif,
                    		b.date_bed,
                    		b.pri_date,
                    		b.today_date,
                    		b.pri_no,
                    		b.today_no,
                    		r.elat,
                    		b.del,
							b.cod_vas CounterStateCode,
							b.rate ConsumptionAverage,
							b.masraf Consumption,
                            Case 
                                When b.del = 0 And b.cod_vas In (4,7,8) Then NULL
                                When b.del = 0 And b.cod_vas Not In (4,7,8) Then b.today_no
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas Not In (4,7,8) Then b.today_no
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas In (4,7,8) Then NULL
                                Else NULL
                            End As PreviousNumber,
                    		Case 
                                When b.del = 0 And b.cod_vas In (4,7,8) Then NULL
                                When b.del = 0 And b.cod_vas Not In(4,7,8) Then b.today_date
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas Not In (4,7,8) Then b.today_date
                                When b.del = 1 And r.elat Not In @validReturnCause And b.cod_vas In (4,7,8) Then NULL
                                Else NULL
                            End As PreviousDateJalali
                         From  [{dbName}].dbo.bed_bes b
                    	 Left Join [{dbName}].dbo.REPAIR r
                    		On b.town=r.town And b.radif=r.radif And b.pri_date>=r.pri_date And b.today_date<=r.today_date
                    	 Where b.radif=@CustomerNumber And b.town=@ZoneId
                    )
                    Select * 
					From 
					(	Select Top 1 
                            c.radif CustomerNumber,
                    		c.PreviousDateJalali,
                    		c.PreviousNumber,
							c.CounterStateCode,
							cv.Title CounterStateTitle,
							c.ConsumptionAverage,
							c.Consumption,
                            c.date_bed RegisterDateJalali
						From Cte c
						Join [Db70].dbo.CounterVaziat cv
							ON c.CounterStateCode=cv.MoshtarakinId
						Where PreviousNumber Is Not Null 
						Order By c.date_bed Desc ,c.Id Desc
					) LatestBill
					Union All
					Select  
							m.radif CustomerNumber,
                    		m.inst_ab PreviousDateJalali,
                    		0 PreviousNumber,
							0 CounterStateCode,
							N'عادی' CounterStateTitle,
							0 ConsumptionAverage,
							0 Consumption,
                            m.inst_ab RegisterDateJalali
					From [{dbName}].dbo.members m
					Where m.radif=@CustomerNumber And m.town=@ZoneId";
        }
    }
}
