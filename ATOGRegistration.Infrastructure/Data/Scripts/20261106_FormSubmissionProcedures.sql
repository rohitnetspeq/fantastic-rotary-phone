/*
    Application save procedures: who created the application, and when it was first submitted.

    udspFormSubmissionSave (first save: a draft, or a straight submission) and udspFormSubmissionUpdate (every later
    save: applicant corrections, an officer's "Edit details", Convert Form B to Form A, workflow steps setting form
    answers).

    - CreatedById / CreatedOn are set once, by the first save: who started the application and when (possibly as a
      draft). Update used to overwrite them with the person saving, so after an officer's edit the officer became the
      application's owner and the created date moved to the last save.
    - SubmittedOn (utblFormBuilderApplications, migration AddApplicationSubmittedOn) is set once, when the application
      first leaves draft: by Save when submitted straight away, by Update when a draft is submitted. Never changed after.
    - LastModifiedById / LastModifiedOn record who saved last and when.

    Needs the SubmittedOn column (run the EF migration first). Otherwise unchanged from the versions in the database
    on 2026-11-06. Rerunnable.
*/
-- Stored with the procedures: needed for filtered indexes, computed columns and the like
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
GO

-- =============================================
-- Author:		Rakib Alam
-- Create date: 23 Aug 2026
-- Description:	Save Application Submission Details
-- Modified:	06 Nov 2026
-- Modification: Sets SubmittedOn when the application is submitted straight away (not for a draft)
-- =============================================
CREATE OR ALTER PROCEDURE [dbo].[udspFormSubmissionSave]
	-- Add the parameters for the stored procedure here
	@AppId nvarchar(450),
	@AppNumber nvarchar(50),
	@AppType nvarchar(100),
	@FormDefinitionId nvarchar(450),
	@Status nvarchar(100),
	@SurveyID bigint,
	@IsConverted bit,
	@FormJson nvarchar(max),
	@UserID nvarchar(450),
	@IPAddress nvarchar(100)

AS
BEGIN
	-- SET NOCOUNT ON added to prevent extra result sets from
	-- interfering with SELECT statements.
	SET NOCOUNT ON;

	declare @code int=0, @msg nvarchar(max), @ID UNIQUEIDENTIFIER, @IsJsonValValid bit=0,@UserName varchar(100);
	DECLARE @Name NVARCHAR(100), @Gender NVARCHAR(50), @Age INT, @DistrictID BIGINT, @BlockID BIGINT, @GPUID BIGINT, @DisabilityTypeID BIGINT;
	select @UserName= ProfileName from AspNetUsers where id=@UserID;
	SET @ID = NEWID();
    begin try
		BEGIN TRANSACTION;
		-- Validate JSON
			IF ISJSON(@FormJson) <> 1
			BEGIN
				set @msg='Error: Json value is invalid. Please check and try again...!'
				set @IsJsonValValid=1;
			END
			if(@IsJsonValValid=0)
			Begin

				SELECT
				@Name = JSON_VALUE(@FormJson, '$.name'),
				@Gender = JSON_VALUE(@FormJson, '$.gender'),
				@Age = TRY_CONVERT( INT, JSON_VALUE(@FormJson, '$.age') ),
				@DistrictID =TRY_CONVERT(BIGINT,JSON_VALUE(@FormJson, '$.district')),
				@BlockID = TRY_CONVERT(BIGINT,JSON_VALUE(@FormJson, '$.block')),
				@GPUID = TRY_CONVERT( BIGINT, JSON_VALUE(@FormJson, '$.gpu') ),
				@DisabilityTypeID = TRY_CONVERT( BIGINT, JSON_VALUE(@FormJson, '$.disabilityType') );

				--Insert into Application Table (SubmittedOn only when it is submitted now, not saved as a draft)
				insert into utblFormBuilderApplications
				(Id,ApplicationNumber,ApplicationType,Status,SurveyID,[Name],DistrictID,BlockID,GPUID,Age,Gender,DisabilityTypeID,IsConverted,CreatedById,CreatedOn,SubmittedOn)
				values
				(@AppId,@AppNumber,@AppType,@Status,@SurveyID,@Name,@DistrictID,@BlockID,@GPUID,@Age,@Gender,@DisabilityTypeID,@IsConverted, @UserID, GETDATE(),
				 CASE WHEN TRY_CONVERT(int, @Status) <> 0 THEN GETDATE() END)

				--Insert into Submission Table
				Insert into utblFormBuilderFormSubmissions
				(Id,ApplicationId,FormDefinitionId,DataJson,SubmittedById,SubmittedOn)
				Values
				(NEWID(),@AppId,@FormDefinitionId,@FormJson,@UserID, GETDATE())

				--Insert into Audit Logs Table
				Insert into utblGenAuditLogs
				(AuditLogID,TimeStamp,SourceName,IDCode,Action,Status,IPAddress,ActionTakenBy,ActionTakenByName)
				Values
				(NEWID(),GetDate(),'utblFormBuilderFormSubmissions',@AppId,Concat(@Name,' Applicant details have been saved successfully'),[dbo].[udfGetApplicationStatusName](@Status),@IPAddress,@UserID,@UserName )

				set @msg=Concat('Success: Application Submit successfully_',@AppId)
			End

		COMMIT TRANSACTION;

	end try
	begin catch
		select @code=ERROR_NUMBER(), @msg=ERROR_MESSAGE()
	end catch

	select @code as Code, @msg as Message
END
GO

-- =============================================
-- Author:		Rakib Alam
-- Create date: 23 Aug 2026
-- Description:	Update Application Submission Details
-- Modified:	30 Sep 2026
-- Modification: Added logic to check last status and set "Modified" if previously submitted or approved
-- Modified:	06 Nov 2026
-- Modification: No longer overwrites CreatedById / CreatedOn (the creator stays the applicant); sets SubmittedOn once
-- =============================================
CREATE OR ALTER PROCEDURE [dbo].[udspFormSubmissionUpdate]
	-- Add the parameters for the stored procedure here
	@SubmissionID nvarchar(450),
	@AppId nvarchar(450),
	@AppType nvarchar(100),
	@FormDefinitionId nvarchar(450),
	@Status nvarchar(100),
	@SurveyID bigint,
	@IsConverted bit,
	@FormJson nvarchar(max),
	@UserID nvarchar(450),
	@IPAddress nvarchar(100)

AS
BEGIN
	-- SET NOCOUNT ON added to prevent extra result sets from
	-- interfering with SELECT statements.
	SET NOCOUNT ON;

	declare @code int=0, @msg nvarchar(max), @ID UNIQUEIDENTIFIER, @IsJsonValValid bit=0,@UserName varchar(100),@Outputmsg varchar(100);
	DECLARE @Name NVARCHAR(100), @Gender NVARCHAR(50), @Age INT, @DistrictID BIGINT, @BlockID BIGINT, @GPUID BIGINT, @DisabilityTypeID BIGINT;
	DECLARE @LastStatus nvarchar(100), @AuditStatus nvarchar(100);

	select @UserName= ProfileName from AspNetUsers where id=@UserID;

	SET @ID = NEWID();
    begin try
		BEGIN TRANSACTION;
		-- Validate JSON
			IF ISJSON(@FormJson) <> 1
			BEGIN
				set @msg='Error: Json value is invalid. Please check and try again...!'
				set @IsJsonValValid=1;
			END
			if(@IsJsonValValid=0)
			Begin

				SELECT
				@Name = JSON_VALUE(@FormJson, '$.name'),
				@Gender = JSON_VALUE(@FormJson, '$.gender'),
				@Age = TRY_CONVERT( INT, JSON_VALUE(@FormJson, '$.age') ),
				@DistrictID =TRY_CONVERT(BIGINT,JSON_VALUE(@FormJson, '$.district')),
				@BlockID = TRY_CONVERT(BIGINT,JSON_VALUE(@FormJson, '$.block')),
				@GPUID = TRY_CONVERT( BIGINT, JSON_VALUE(@FormJson, '$.gpu') ),
				@DisabilityTypeID = TRY_CONVERT( BIGINT, JSON_VALUE(@FormJson, '$.disabilityType') );


				SELECT @LastStatus = [dbo].[udfGetApplicationStatusName](Status)
				FROM utblFormBuilderApplications
				WHERE id = @AppId;


				--Update into Application Table (CreatedById / CreatedOn stay: who applied and when)
				Update utblFormBuilderApplications set
				ApplicationType=@AppType,  Status=@Status,  SurveyID=@SurveyID,
				[Name]=@Name,  DistrictID=@DistrictID,  BlockID=@BlockID,  GPUID=@GPUID,
				Age=@Age,  Gender=@Gender,  DisabilityTypeID=@DisabilityTypeID,  IsConverted=@IsConverted,
				LastModifiedById=@UserID,  LastModifiedOn=GetDate(),
				-- First time it leaves draft (e.g. a draft submitted now): when it was submitted; kept after that
				SubmittedOn = CASE WHEN SubmittedOn IS NULL AND TRY_CONVERT(int, @Status) <> 0 THEN GETDATE() ELSE SubmittedOn END
				Where id=@AppId

				--Update into Submission Table
				Update utblFormBuilderFormSubmissions set
				FormDefinitionId=@FormDefinitionId,  DataJson=@FormJson,
				SubmittedById=@UserID,  SubmittedOn=GETDATE(),
				LastModifiedById=@UserID,  LastModifiedOn=GETDATE()
				where Id=@SubmissionID and ApplicationId=@AppId

				Set @Outputmsg=(select Case When @IsConverted=1 then 'Applicant details have been Converted From Form B to Form A successfully' else 'Applicant details have been updated successfully' End)

				--Determine Audit Status based on last application status
				-- If previously Submitted, Approved, or Returned - set status to "Modified"
				IF @LastStatus IN ('Submitted', 'Approved', 'Returned')
				BEGIN
					SET @AuditStatus = 'Modified';
				END
				ELSE
				BEGIN
					SET @AuditStatus = [dbo].[udfGetApplicationStatusName](@Status);
				END

				--Insert into Audit Logs Table
				Insert into utblGenAuditLogs
				(AuditLogID,TimeStamp,SourceName,IDCode,Action,Status,IPAddress,ActionTakenBy,ActionTakenByName)
				Values
				(NEWID(),GetDate(),'utblFormBuilderFormSubmissions',@AppId,Concat(@Name,' ' ,@Outputmsg),
				@AuditStatus,@IPAddress,@UserID,@UserName )

				set @msg=Concat('Success: ',@Outputmsg,'_',@AppId)
			End

		COMMIT TRANSACTION;

	end try
	begin catch
		select @code=ERROR_NUMBER(), @msg=ERROR_MESSAGE()
	end catch

	select @code as Code, @msg as Message
END
GO
