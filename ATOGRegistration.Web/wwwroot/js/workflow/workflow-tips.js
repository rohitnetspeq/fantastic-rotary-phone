/* Help shown by the (?) next to a setting in the designer drawer: why it exists, how to set it, and the kind of
   workflow that needs it. Keys are passed to group() / checkbox() in workflow-settings.js. */
(function (window) {
    'use strict';

    window.WorkflowTips = {
        // ---- workflow
        fieldForm: {
            why: 'Field lists in the designer (conditions, editable fields, fields to set, date fields) are read from this form.',
            how: 'Pick the application form of the service. It is filled in automatically from the service using this workflow.',
            when: 'Every workflow that looks at, unlocks or sets answers of the form. Without it, those pickers stay empty.'
        },
        stepName: {
            why: 'Shown on the canvas, in the officer\'s list, the application history and as the application\'s stage.',
            how: 'A short name of what happens here, e.g. "Block verification" or "DSWO approval".',
            when: 'Every step.'
        },

        // ---- assignment
        assignBy: {
            why: 'Decides who gets the task when the application reaches this step.',
            how: 'Role(s): everyone with the role. Permission: everyone holding a permission key. A specific user: one named person. '
                + 'Earlier step: the same officer who handled that step (e.g. the inspector who visited also issues the order).',
            when: 'Role is the usual choice. Use a specific user only for one-person offices; it stops working when that person moves.'
        },
        permission: {
            why: 'Lets the permission matrix decide who acts, instead of a role.',
            how: 'Pick the permission key. Optionally tick a role too: then officers need both.',
            when: 'When several roles may act but only some officers within them are allowed.'
        },
        roles: {
            why: 'Officers with any ticked role may act on the task.',
            how: 'Tick one or more roles. Combine with Jurisdiction to limit them to the application\'s area.',
            when: 'Almost every officer step.'
        },
        user: {
            why: 'Sends every application at this step to one named person.',
            how: 'Type two letters of a name, e-mail or mobile number and pick the user.',
            when: 'Only for a post held by one person with no stand-in. Prefer a role, so the workflow survives transfers.'
        },
        earlierStep: {
            why: 'Gives the task to whoever acted on an earlier step of this application.',
            how: 'Pick the earlier officer step.',
            when: 'The same officer must continue, e.g. the verifying officer also uploads the report.'
        },
        jurisdiction: {
            why: 'Limits the task to officers mapped to the application\'s district, block or GPU.',
            how: 'Pick the level. Officers\' zones are kept in Workflows → Users & zones (or Official Mapping). State = no area filter.',
            when: 'Field offices (block or district officers). Head-office steps use State.'
        },
        distribution: {
            why: 'Decides whether eligible officers share the task or one of them gets it straight away.',
            how: 'Shared pool: it appears for every eligible officer and the first to act (or pull) takes it. '
                + 'One officer: the workflow picks one eligible officer automatically.',
            when: 'Pool when several officers cover the same area. One officer when work must be spread evenly or each case needs an owner from the start.'
        },
        pickOfficer: {
            why: 'How the workflow chooses the officer when it hands the task to one officer.',
            how: 'Fewest open tasks balances the load; Round robin takes turns.',
            when: 'Only with "One officer, chosen automatically".'
        },
        orgUnit: {
            why: 'Adds a department / section condition on top of role and jurisdiction, from the postings kept in Workflows → Organisation.',
            how: 'Applicant\'s own unit: e.g. a leave request goes to the head of the applicant\'s section. Unit above: their department. '
                + 'Specific units: officers posted there.',
            when: 'Only office workflows where the route depends on where people are posted (employee requests, file movement). '
                + 'Citizen service workflows leave it unused: role and jurisdiction are enough.'
        },
        designation: {
            why: 'Requires a designation (e.g. Under Secretary) on top of the role.',
            how: 'Tick the designations allowed; leave all unticked for any. With a department too, both must be in the same posting.',
            when: 'Only when a role is shared by several ranks and the step needs a particular rank, e.g. approval by Under Secretary or above.'
        },

        // ---- officer step
        sla: {
            why: 'Sets a deadline for the officer\'s task.',
            how: 'Hours from when the task is created. Leave empty for no deadline.',
            when: 'Steps with a service-level commitment (e.g. 72 hours for verification). '
                + 'When it passes nothing moves on its own: the task is flagged overdue in the lists and KPIs, and reminders are sent '
                + '(to the assigned officer, or everyone eligible for a pool task).'
        },
        requirePull: {
            why: 'Officers take the application before acting, so two officers do not work on the same one.',
            how: 'Tick it; the status becomes "In progress" while the officer has it.',
            when: 'Pool steps with several officers. Not needed when the task goes to one officer.'
        },
        allowRelease: {
            why: 'Lets the officer put a pulled application back for someone else.',
            how: 'Tick it and, if you like, rename the button.',
            when: 'Officers may pull by mistake or go on leave.'
        },
        verifiesOfflinePayments: {
            why: 'The officers of this step check bank receipts of fees the applicant paid offline.',
            how: 'Tick it. They get "Verify BR" (on the application and in the list\'s Take action menu) to accept or reject the receipt; '
                + 'forwarding, returning or rejecting the application does not decide the receipt (unless a button is set to). '
                + 'Tick "Only when the fees are settled" on the forward/approve button so it waits for the accepted receipt.',
            when: 'Fee stages that accept offline payment (Admin → Payments → Fee stages). Usually the first step that checks the application.'
        },
        reassign: {
            why: 'Lets a supervisor hand an application waiting here, pulled by an officer or still in the pool, to the right officer.',
            how: 'Choose who may do it (role, permission or user). They pick an officer eligible for this step; the status stays and the history shows the change.',
            when: 'Officers on leave, uneven workload, or a section head who allots applications to the officers below.'
        },
        formAccess: {
            why: 'Whether the officer only reads the application or may correct / complete it.',
            how: 'Choose Edit, then tick the fields the officer may change (none ticked = the whole form).',
            when: 'Officers fill in "Filled later" questions (e.g. inspection date) or fix small mistakes without returning the application.'
        },
        editableFields: {
            why: 'Limits what may be changed at this step.',
            how: 'Fields come from the workflow\'s Form for field lists. Leave all unticked to allow the whole form.',
            when: 'Whenever only some answers belong to this step.'
        },
        stageForm: {
            why: 'An extra form the officer fills at this step (inspection report, site verification), kept with the application.',
            how: 'Build it in the Form Builder, mark it as a report form in Workflows → Report forms, then pick it here and set "Step form" on each action.',
            when: 'Inspections and verifications that need structured findings, not just remarks.'
        },

        // ---- actions
        actionLabel: {
            why: 'The button the officer clicks.',
            how: 'A verb, e.g. Approve, Forward to DSWO, Return for correction.',
            when: 'Every action.'
        },
        behaviour: {
            why: 'Decides where the application goes when the button is clicked.',
            how: 'Follow its arrow: you draw where it goes. The others are decided by the workflow: back to the sender, to the applicant, '
                + 'on hold, to a step the officer picks, marked to another officer for remarks, transferred, or a page of your own.',
            when: 'Use "Follow its arrow" for forward / approve / reject; the others for returns and hand-overs.'
        },
        buttonStyle: {
            why: 'The colour of the button.',
            how: 'Primary for the main action, Danger for reject, Warning for returns.',
            when: 'Optional.'
        },
        remarks: {
            why: 'Whether the officer writes remarks with the action.',
            how: 'Required for anything that needs a reason; returns, holds and rejections always require them.',
            when: 'Every action; usually optional for approval.'
        },
        document: {
            why: 'The officer attaches a file with the action (kept in the history).',
            how: 'Optional or Required, and a label such as "Verification report".',
            when: 'Signed reports, orders or scanned letters.'
        },
        prefillMappings: {
            why: 'The report form starts with the applicant\u2019s answers even where its questions are named differently.',
            how: 'Pick the report question and the application question it copies. When both are lists, map the columns '
                + 'named differently; one report row is made per application row, and cells with the same names come along.',
            when: 'Verification sheets, inspection reports and checklists that repeat the applicant\u2019s details or plots. '
                + 'The officer can change the copied answers unless the question is read-only in the Form Builder.'
        },
        thenAction: {
            why: 'One button whose dialog has two steps: fill and save a form, then do the rest with it (e.g. download it, sign it and upload the signed copy).',
            how: 'On a "stay" button with its own form, pick the button for step 2. That button is no longer shown on its own; '
                + 'after step 1 saves, its dialog opens with a step indicator. Once the form is saved, the button opens at step 2, '
                + 'with a link back to change the form.',
            when: 'Marking order: "Submit verification" (plot-wise form) then "Upload signed verification". Keep "Forward to RO" '
                + 'disabled until then with Enabled only when: Upload signed verification — taken, has a value.'
        },
        documentReport: {
            why: 'The officer downloads a report saved on the application, signs it and uploads the signed copy with this button.',
            how: 'Pick the report form. The dialog offers its latest saved copy as a PDF (laid out by the form’s print settings, '
                + 'e.g. with signature boxes) above the upload box, and the button stays disabled until that report is saved.',
            when: 'E.g. a plot-wise verification saved with a "Save verification" button (or at an earlier step), then '
                + '"Forward to RO" with the signed verification required.'
        },
        actionForm: {
            why: 'A report form saved with this button, kept in the application\'s history and usable in later conditions.',
            how: 'The step\'s form is shown on the page above the buttons, so the officer fills it while reading the application, '
                + 'then clicks Approve / Forward. Its own form opens in the button\'s dialog, next to the remarks. '
                + 'Both are autosaved while filled in.',
            when: 'Step\'s form: the inspection or verification every decision needs. Own form: what only this decision needs, '
                + 'e.g. a rejection checklist, hold details or an objection record.'
        },
        finalApproval: {
            why: 'Marks the application approved when this button is clicked, before it reaches an End.',
            how: 'Tick it on the approving action.',
            when: 'Approval comes before later steps (payment, certificate generation).'
        },
        pickFields: {
            why: 'The officer chooses which answers the applicant may change.',
            how: 'Tick it; optionally limit the fields offered (from the Form for field lists).',
            when: 'Returns where only a few answers or documents need correcting.'
        },
        resubmitTo: {
            why: 'Where the application goes after the applicant resubmits.',
            how: 'Back to this step (same officer, or the step\'s pool if they can no longer act), another officer step / Condition, '
                + 'or start the workflow again as a fresh submission.',
            when: 'Change it only when someone else should check the correction, or when a corrected application must go through every check again.'
        },
        allowedSteps: {
            why: 'Which steps the officer may send the application to.',
            how: 'Any step already passed, or only the steps ticked.',
            when: 'Sending back several levels, e.g. HQ back to the block.'
        },
        consultRoles: {
            why: 'Who the officer may mark the application to for remarks. It comes back to the same officer.',
            how: 'Tick the roles; the officer picks one person from them.',
            when: 'Opinions from another office (legal, accounts) without moving the application.'
        },
        transferTo: {
            why: 'Who the officer may hand the task over to. The application stays at this step.',
            how: 'Officers of this step: same role, jurisdiction and posting. Or a role / permission (in the application\'s area at the level you pick), '
                + 'or one specific user.',
            when: 'Re-allocating work: officer on leave, wrong officer, or a supervisor passing it to a subordinate.'
        },
        jurisdiction: {
            why: 'Moves an application to other values of its jurisdiction levels (any master list: District › Office › Location code, '
                + 'Division › Range › Beat, …), e.g. the applicant chose the wrong office.',
            how: 'Tick the levels the officer may change; none ticked: every level the form asks. The form\'s questions with '
                + '"Choices from master → Jurisdiction" are updated. Whether the application moves to the new district\'s own '
                + 'workflow is set on the application type.',
            when: 'Wrong district / office chosen, or the applicant moved.'
        },
        pageUrl: {
            why: 'Your own page takes over when the button is clicked.',
            how: 'An address in this application; {subjectId}, {formId} and {actionKey} are filled in.',
            when: 'Screens the workflow cannot build, e.g. converting to another form.'
        },
        showWhen: {
            why: 'Shows the button only for some applications.',
            how: 'Add conditions on form answers (data.…), application properties (subject.…) or the applicant\'s posting; all must hold. '
                + 'For a list (dynamic panel, matrix, several answers, files) "Compare" tests its number of rows, a column\'s total, '
                + 'smallest, largest or average, or any / every row\'s column; "Only rows where" counts just the matching rows.',
            when: 'E.g. "Convert to Form A" only when subject.formName = Form B; "Approve" only when the members list has more than 3 rows.'
        },
        setFields: {
            why: 'Writes values into the application when this happens, e.g. approval date, validity, approving officer.',
            how: 'Form answers come from the workflow\'s Form for field lists. Application record columns (system fields) are listed after them. '
                + 'Pick the field, then its value: fixed, today ± a period, a copied answer, the officer, the remarks or the application number.',
            when: 'Recording decisions on the application itself, e.g. ValidTill = today + 1 year on approval.'
        },
        statusShown: {
            why: 'Your own name and colour for the status while the application is here, e.g. "Pending with DSWO".',
            how: 'Add a status in Workflows → Statuses with the matching "Shown for", then pick it here. Empty = the built-in name.',
            when: 'When applicants or officers need to see where exactly the application is.'
        },
        customCode: {
            why: 'Your own code behind the button (dialog, submit or API).',
            how: 'Fill only what you replace; see docs/workflow_custom_actions.md.',
            when: 'Developers only.'
        },

        // ---- other steps
        documentLabel: {
            why: 'The name of the document generated at this step.',
            how: 'e.g. Trade Licence. The service\'s generation screen reports when it is done.',
            when: 'Certificate / licence generation steps.'
        },
        applicantMust: {
            why: 'What the applicant does at this stage.',
            how: 'Correct, provide "Filled later" answers, upload documents, or acknowledge.',
            when: 'Fixed applicant stages every application passes. For a reviewer\'s ad-hoc return, use the review\'s "Return to applicant" button.'
        },
        shownAs: {
            why: 'The built-in status while the applicant has it.',
            how: 'Returned for correction or On hold for corrections; Pending with applicant when the step is part of the process '
                + '(provide documents, pay fees), so reports do not count it as a return.',
            when: 'Every applicant stage.'
        },
        deadlineDays: {
            why: 'How long the applicant has.',
            how: 'Days; then choose to keep reminding or follow "deadline passed".',
            when: 'Corrections or documents that must arrive by a date.'
        },
        eventKey: {
            why: 'The name your application uses to report the event (e.g. payment received).',
            how: 'A short key such as "payment"; conditions can check it as events.<key>.',
            when: 'Waiting for something outside the workflow.'
        },
        prefillForm: {
            why: 'A senior officer may need to correct an inspection note or report filled at an earlier step.',
            how: 'Give the button that report form as its own form and tick this: it opens with the latest answers; saving adds a new version, the earlier ones stay in the history.',
            when: 'Editing reports of earlier steps (e.g. the Special Secretary corrects the inspection note).'
        },
        prefillFromApplication: {
            why: 'An officer\u2019s table often starts from what the applicant entered: one valuation row per plot, one inspection row per item.',
            how: 'Give the report form questions with the same names as the application\u2019s (a dynamic panel "plots" with the same inner names, plus the officer\u2019s own, e.g. rate). '
                + 'Until the report is first saved, it opens with the application\u2019s answers to those questions; the officer completes the rest. A total can be an expression question.',
            when: 'Valuation, assessment or inspection tables built from the applicant\u2019s rows.'
        },
        waiverPreset: {
            why: 'Late fees, backlog fees or penalties are often waived by order before the applicant pays.',
            how: 'Tick "can be waived" on those fee lines (Payments → Fees), add a Record-only button here and choose Waive charges with the fee\'s purpose.',
            when: 'Payment pending after approval, or any step where an officer may reduce the fee.'
        },
        officerActions: {
            why: 'Officers sometimes need to record something while the application waits, e.g. waive a late fee while the payment is pending.',
            how: 'Add a button (it only records: remarks, its own form, a document, field updates) and tick the roles that may use it.',
            when: 'Payment pending, waiting for a report, or any wait where officers still take part.'
        },
        documentChecks: {
            why: 'Officers record whether each uploaded document is fine, so nothing is forwarded unchecked and the applicant is told exactly what to replace.',
            how: 'Tick it; the application page lists the documents with a status and remarks. A check counts only for the file it was made on: '
                + 'a replaced file must be checked again. Each step keeps its own checks; earlier steps\u2019 checks are shown for reference.',
            when: 'Verification steps (operator, department verifier, head surveyor).'
        },
        requireDocumentsVerified: {
            why: 'Forwarding should wait until every document is checked and fine.',
            how: 'Tick it on Forward / Verify: the button stays disabled, saying which documents are still to verify.',
            when: 'The forward button of a step that checks documents.'
        },
        returnCheckedDocuments: {
            why: 'The applicant should replace only the documents that are wrong, and know why.',
            how: 'Every return or hold (not one for the payment only) sends the documents marked for re-upload: their statuses and remarks join the remarks, and they are added to the fields the officer picked (a whole-form return stays whole). '
                + 'Tick it to make the button a re-upload request: it stays disabled until a document is marked, and the applicant may change only the marked documents (plus any fields picked).',
            when: 'Return to applicant at a step that checks documents.'
        },
        keepOnResubmit: {
            why: 'Whether a resubmitted application is checked again from scratch.',
            how: 'Ticked (default): only the documents the applicant replaced lose their checks. Unticked: every document is checked again.',
            when: 'Untick when the rules say a resubmission is a fresh check.'
        },
        remarksMinLength: {
            why: 'Remarks like "ok" or "." tell the applicant or the next officer nothing.',
            how: 'Enter the number of characters remarks need when given, e.g. 8.',
            when: 'Returns, rejections, holds.'
        },
        otp: {
            why: 'A sensitive decision (e.g. final approval) is confirmed by the officer with a code sent to their own mobile or e-mail.',
            how: 'Tick it and, if you like, choose who sends it and the length, minutes and tries of the code. In the dialog the officer presses '
                + '"Send code" and enters it; a wrong or expired code stops the action.',
            when: 'Final approval, issuing certificates, rejecting, or any action the officer must confirm personally.'
        },
        applicantMayChange: {
            why: 'Sometimes only the payment is wrong, e.g. an unreadable or wrong bank receipt, and the answers must not change.',
            how: 'Choose "Only the payment": the form opens read-only with the fee box, the bank receipt waiting is rejected, '
                + 'and the applicant resubmits once a new receipt is uploaded or the fee is paid online. It comes back to this step.',
            when: 'Bank receipt checks at a step that verifies offline payments.'
        },
        receiptOutcome: {
            why: 'Whether this button accepts, rejects or leaves alone the bank receipts waiting for verification.',
            how: 'Leave the default (approving accepts, returning rejects) or choose. Leave them waiting when you return the application '
                + 'only for a document, so a good receipt is not rejected.',
            when: 'Steps that verify offline payments.'
        },
        feeAssessment: {
            why: 'Many fees are fixed by an officer: an inspector works them out, a higher officer revises them, some charges are exempted.',
            how: 'Tick it and name the fee. The officer sees the fee worked out from its fee lines (or as assessed at an earlier step, or nothing), '
                + 'changes it as allowed here and saves it: the saved assessment is what the applicant pays. Each save is kept in the history.',
            when: 'Inspection / scrutiny steps that fix the fee, and the steps that may revise it. The fee needs no fee lines at all; '
                + 'add a fee stage for it (Admin → Payments → Fee stages) to set online / offline payment.'
        },
        requireFeeAssessment: {
            why: 'The application should not move on before the officer has fixed the fee.',
            how: 'Tick it on the forwarding button: it is refused until the fee assessment of this step is saved.',
            when: 'Inspection steps whose officer must assess the fee.'
        },
        requirePaidFees: {
            why: 'Some decisions must wait until the fee is settled.',
            how: 'Tick it: the button is refused while a bank receipt awaits verification, was not accepted with the fee still unpaid, '
                + 'or an online payment awaits the bank\'s confirmation.',
            when: 'Final approval, issuing a certificate.'
        },
        pickNextOfficer: {
            why: 'Some departments name the officer who takes the application next instead of leaving it in a pool.',
            how: 'Choose optional or required; the next step must be assigned by role or permission. The list follows that step\'s jurisdiction and posting rules.',
            when: 'An inspector forwarding to a chosen BO, a section head marking to a dealing assistant.'
        },
        externalCheck: {
            why: 'Some facts come from another department\u2019s system: land records, a company register, a vehicle register.',
            how: 'Your administrator sets the check up once (ExternalChecks in the site settings: address, key, values kept). Pick it on the button; '
                + 'when pressed, the system is asked with the application\u2019s answers. A required check that fails refuses the action.',
            when: 'Verifying a Land Parcha before forwarding, confirming a registration number.'
        },
        receiptVerifierStep: {
            why: 'In some offices the officer who handled the application checks its bank receipt, not a pool of accounts staff.',
            how: 'Choose the officer step; the officer who last acted there sees the receipt at Bank Receipts. Keep or clear the roles above (either may verify).',
            when: 'The dealing officer verifies the fee their application asked for, e.g. a block officer after approval.'
        },
        takeBack: {
            why: 'A supervisor sometimes has to pull an application back from a junior officer, to send it to someone else or back to the applicant.',
            how: 'Choose who may take it back (roles in the application\u2019s area, a permission or a user) and the step it comes back to (default: the officer step that sent it here). '
                + 'They must work at that step; the application arrives there assigned to them, and that step\u2019s buttons decide what happens next.',
            when: 'A range officer taking a case back from a beat officer; a section head recalling a file from a dealing assistant.'
        },
        suggestions: {
            why: 'Officers often enter values that can be worked out: a fee with a late fine, an area from the application, a figure from an earlier licence.',
            how: 'Pick the question and write a formula. It is worked out when the form opens and filled in while the question is empty; the officer may change it. '
                + 'Example: renewal.afterGrace ? 2000 + (renewal.daysLate - renewal.graceDays) * 10 : 2000.',
            when: 'Assessment and verification forms whose answers usually follow from the data.'
        },
        appointment: {
            why: 'Inspections and visits take an officer\u2019s day; two applications must not be booked for the same officer at the same time.',
            how: 'Say what is booked, a day (with how many a day) or a time (with how long), and whose time: the officer pressing the button or the one picked for the next step. '
                + 'The dialog asks the date; a day or time already full is refused. Booking again with the same button moves the earlier booking.',
            when: 'Field inspections, site visits, hearings, interviews.'
        },
        editAfterEnd: {
            why: 'Some details change after approval (a liaison officer, a contact number) and must be corrected by an authorised officer, with a record.',
            how: 'Tick the questions that may change and choose the roles or permission. The form opens with only those questions open; the server keeps every other answer. '
                + 'The history shows each change, old and new, with the officer and time.',
            when: 'Corrections after approval that do not need a new application.'
        },
        receiptVerifierRoles: {
            why: 'A fee paid at the bank needs someone to check the bank receipt before the application moves on.',
            how: 'Use the fee\'s purpose as the event key, allow offline payment on its fee stage, and tick the roles (optionally a jurisdiction) that check receipts at Bank Receipts.',
            when: 'Fees paid after approval (payment pending) or at any point where no officer step reviews the receipt.'
        },
        waitStatus: {
            why: 'The built-in status while waiting.',
            how: 'Pick the closest; add your own name in Workflows → Statuses.',
            when: 'Every wait.'
        },
        doneWhen: {
            why: 'Skips the wait when it is already done.',
            how: 'Conditions checked on arrival, e.g. subject.paymentStatus = Paid.',
            when: 'The event may happen before the application gets here.'
        },
        days: {
            why: 'Length of the waiting period.',
            how: 'Days, counted from arrival or from date answers.',
            when: 'Objection periods, notices.'
        },
        countFrom: {
            why: 'When the waiting period starts.',
            how: 'On arrival, or from date questions of the application / report forms (the latest one).',
            when: 'Use dates when the period starts from a notice date rather than today.'
        },
        notifyTo: {
            why: 'Who receives the message.',
            how: 'Tick any number: the applicant; the officer who took the action; the next officer (the one picked with "officer picks who acts next", '
                + 'or assigned, at the step after this; while it waits in the pool, that step’s officers); the officer of an earlier step; users with roles '
                + '(optionally only those covering the application’s jurisdiction); or one user. Place the Notify step on any arrow, e.g. between two officer steps: '
                + 'the button still leads to the step after it.',
            when: 'Informing people without giving them a task, e.g. telling the chosen officer an application was sent to them, or the inspector that the district approved it.'
        },
        notifyChannels: {
            why: 'How the message goes out.',
            how: 'Tick email, SMS and/or the Sikkim GO app. None ticked: all of them. Email and SMS need no switch, only the site’s mail server and SMS gateway '
                + '(a site can stop them with Workflow:Notifications:EmailEnabled / Sms:Enabled = false); the app needs SsoServices:Notifications:Enabled.',
            when: 'An SMS only for the applicant (e.g. "approved"), an email only for officers, or no SMS for routine steps.'
        },
        notifySms: {
            why: 'Every SMS text must be registered on DLT with its own template id, so each Notify step can have its own.',
            how: 'Paste the registered text and put the fill-ins where it has its variables ({#var#}), e.g. "Your application {number} is put on hold. Reason: {remarks}". '
                + 'Each fill-in is cut to 30 characters. Enter the template id DLT gave it. Empty: the site’s SMS text for Notify steps.',
            when: 'Different SMS per event, as most services send: submitted, on hold, rejected, approved, site visit on {appointment.date}.'
        },
        endOutcome: {
            why: 'The final status the application gets here.',
            how: 'Only final statuses can end a workflow: Approved, Completed, Rejected, Withdrawn (Cancelled is set by an after-end action). '
                + 'The other statuses (Under review, In progress, Returned, On hold, Payment pending…) are set by the steps along the way.',
            when: 'Every End. Give it your own name in Workflows → Statuses with that "Shown for".'
        }
    };
})(window);
