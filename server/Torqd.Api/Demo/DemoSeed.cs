using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Engineering;
using Torqd.Api.Files;
using Torqd.Api.Forms;
using Torqd.Api.Forms.Built;
using Torqd.Api.Planning;
using Torqd.Api.Quality;
using Torqd.Api.Services;
using Torqd.Api.Work;

namespace Torqd.Api.Demo;

/// <summary>
/// Fills an empty demo database. It does not run unless DEMO_MODE is on, and it does not run again once accounts exist.
/// Every part, drawing, document, person, supplier and customer here is fictional.
/// </summary>
public static class DemoSeed
{
    const string CompanyName = "DMA Industries";

    public static async Task RunAsync(IServiceProvider sp, CancellationToken ct = default)
    {
        var config = sp.GetRequiredService<IConfiguration>();
        if (!DemoMode.On(config)) return;
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Torqd.Api.Demo");
        var db = sp.GetRequiredService<TorqdDb>();
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock(84261001)", ct);
        try
        {
            if (await db.Settings.AnyAsync(s => s.Key == DemoMode.SeededKey, ct) || await db.Users.AnyAsync(ct))
            {
                log.LogInformation("Demo seed skipped; the database already has accounts.");
                return;
            }
            var email = DemoMode.Read(config, "DEMO_ADMIN_EMAIL");
            var password = DemoMode.Read(config, "DEMO_ADMIN_PASSWORD");
            if (email is null || Validate.Email(email) is not null)
                throw new InvalidOperationException("DEMO_ADMIN_EMAIL must be set to a valid email before the demo database can be seeded.");
            if (Validate.Password(password) is not null)
                throw new InvalidOperationException("DEMO_ADMIN_PASSWORD must be set and be at least 10 characters before the demo database can be seeded.");

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            try
            {
                await FillAsync(sp, db, email, password!, ct);
                db.Settings.Add(new AppSetting { Key = DemoMode.SeededKey, Value = "1" });
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
            log.LogInformation("Demo seed finished.");
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(84261001)");
        }
    }

    static async Task FillAsync(IServiceProvider sp, TorqdDb db, string adminEmail, string adminPassword, CancellationToken ct)
    {
        var hasher = sp.GetRequiredService<IPasswordHasher<User>>();
        var files = sp.GetRequiredService<FileService>();
        var store = sp.GetRequiredService<IFileStore>();
        var forms = sp.GetRequiredService<FormsService>();
        var docs = sp.GetRequiredService<DocumentApproval>();
        var audit = sp.GetRequiredService<AuditTrail>();

        var adminRole = Role("Admin", "Full access.", Permissions.Keys);
        var qualityRole = Role("Quality", "Quality technicians.", [Permissions.FormsSignOff, Permissions.NcrDecide, Permissions.WoSignOff, Permissions.WiApprove]);
        var engRole = Role("Engineering", "Engineers.", [Permissions.DrawingsEdit, Permissions.DrawingsRevise, Permissions.WiEdit, Permissions.PlanningApprove, Permissions.PartsLink]);
        db.Roles.AddRange(adminRole, qualityRole, engRole);

        var admin = User("Alex Morgan", adminEmail, adminPassword, adminRole, hasher);
        var tech = User("Priya Shah", "priya.shah@example.com", Secret(sp, "DEMO_TECH_PASSWORD"), qualityRole, hasher);
        var engineer = User("Luis Ortega", "luis.ortega@example.com", Secret(sp, "DEMO_ENGINEER_PASSWORD"), engRole, hasher);
        db.Users.AddRange(admin, tech, engineer);
        await db.SaveChangesAsync(ct);
        audit.ActAs(admin.Id, admin.DisplayName);
        var actor = new Actor(admin.Id, admin.DisplayName);
        var now = DateTime.UtcNow;

        db.Settings.Add(new AppSetting { Key = CompanyEndpoints.NameKey, Value = CompanyName });

        var site = new Site { Name = "Riverton Plant", NameKey = "riverton plant", IsMain = true };
        db.Sites.Add(site);
        admin.SiteId = site.Id; tech.SiteId = site.Id; engineer.SiteId = site.Id;

        var customer = new Customer { Name = "Northline Fleet Parts", NameKey = "northline fleet parts", SortOrder = 1 };
        db.Customers.Add(customer);
        var (score, rating) = QmsRules.Score(200, 98, 9, 0);
        var supplier = new Supplier
        {
            Code = "SUP-0001", CodeKey = "SUP-0001", Name = "Harbor Castings", Commodity = "Housings and brackets",
            SupplierType = "Component", Certification = "ISO 9001", CertificateExpires = new DateOnly(2027, 6, 30),
            Risk = "Medium", ContactName = "Sam Keene", ContactEmail = "sam.keene@harborcastings.example",
            Phone = "555-0148", Country = "Canada", Status = "Approved",
            QualityRequirements = "Dimensional report with each lot. Material cert on request.",
            CreatedByName = admin.DisplayName, UpdatedByName = admin.DisplayName,
        };
        db.Suppliers.Add(supplier);
        db.SupplierScorecards.Add(new SupplierScorecard
        {
            SupplierId = supplier.Id, Period = "2026-Q4", QualityPpm = 200, OnTimePercent = 98, Responsiveness = 9,
            ScarCount = 0, Score = score, Rating = rating, Comments = "Two lots late in October. Dimensions were in tolerance.",
            CreatedByName = admin.DisplayName,
        });

        var lineNames = new[] { ("Fuel Pumps", "FP", "Electric and mechanical fuel pumps."), ("Water Pumps", "WP", "Engine coolant pumps."), ("Brake Calipers", "BC", "Hydraulic brake calipers.") };
        var lines = new Dictionary<string, ProductLine>();
        var drawFolders = new Dictionary<string, DrawingFolder>();
        var wiFolders = new Dictionary<string, WorkInstructionFolder>();
        for (var i = 0; i < lineNames.Length; i++)
        {
            var (name, code, desc) = lineNames[i];
            var line = new ProductLine { Name = name, NameKey = name.ToLowerInvariant(), Description = desc, NumberCode = code, SortOrder = i + 1 };
            lines[name] = line;
            db.ProductLines.Add(line);
            var df = new DrawingFolder { Name = name, NameKey = name.ToLowerInvariant(), CreatedByName = engineer.DisplayName };
            var wf = new WorkInstructionFolder { Name = name, NameKey = name.ToLowerInvariant(), CreatedByName = engineer.DisplayName };
            drawFolders[name] = df;
            wiFolders[name] = wf;
            db.DrawingFolders.Add(df);
            db.WorkInstructionFolders.Add(wf);
        }
        await db.SaveChangesAsync(ct);

        var catalog = new (string Line, string Number, string Description, string Drawing, string Material, double W, double H, double Bore, bool Round, string Note)[]
        {
            ("Fuel Pumps", "FP-10001", "Electric fuel pump assembly", "DWG-10001", "Aluminum 6061", 148, 52, 38, false, "Service assembly. Outlet faces the harness end."),
            ("Fuel Pumps", "FP-10002", "Pump inlet strainer", "DWG-10002", "Stainless 304", 42, 42, 18, false, "Press into the inlet before the pump is closed."),
            ("Fuel Pumps", "FP-10003", "Pump motor housing", "DWG-10003", "Aluminum 6061", 96, 64, 52, false, "Do not machine the bearing bore after anodize."),
            ("Fuel Pumps", "FP-10004", "Outlet check valve", "DWG-10004", "Brass", 28, 36, 8, false, "Spring seats against the outlet face."),
            ("Water Pumps", "WP-20001", "Coolant pump assembly", "DWG-20001", "Cast iron", 160, 110, 72, false, "Impeller clearance is set at assembly."),
            ("Water Pumps", "WP-20002", "Pump impeller", "DWG-20002", "Polymer", 88, 22, 16, true, "Balance before it goes into the housing."),
            ("Water Pumps", "WP-20003", "Pump housing", "DWG-20003", "Aluminum", 140, 120, 80, false, "Seal bore is finished at the supplier."),
            ("Brake Calipers", "BC-30001", "Front caliper assembly", "DWG-30001", "Ductile iron", 120, 78, 44, false, "Bleed screw stays at the top in the vehicle."),
            ("Brake Calipers", "BC-30002", "Caliper piston", "DWG-30002", "Steel", 44, 36, 0, true, "Chrome face. Do not grip it in a vise."),
            ("Brake Calipers", "BC-30003", "Brake pad clip", "DWG-30003", "Spring steel", 62, 18, 0, false, "One clip per pad ear."),
        };

        var parts = new Dictionary<string, Part>();
        foreach (var (i, row) in catalog.Select((row, i) => (i, row)))
        {
            var line = lines[row.Line];
            var part = new Part
            {
                ProductLineId = line.Id, PartNumber = row.Number, PartKey = row.Number.ToLowerInvariant(),
                Description = row.Description, DrawingNumber = row.Drawing, Customer = customer.Name,
                Upc = $"9991000100{(i + 1):00}", Notes = row.Note, Attributes = CrossRefs(row.Line, row.Number),
                CreatedByName = engineer.DisplayName, UpdatedByName = engineer.DisplayName,
            };
            var pdf = DemoPapers.Drawing(new DemoDrawing(row.Drawing, row.Number, row.Description, row.Material, row.W, row.H, row.Bore, row.Round));
            if (System.Text.Encoding.ASCII.GetString(pdf).Contains("DMA", StringComparison.Ordinal))
                throw new InvalidOperationException("A demo drawing contained a company mark that is not allowed.");
            var (key, size) = await Put(store, pdf, "application/pdf", ct);
            var drawing = new Drawing
            {
                DrawingNumber = row.Drawing, NumberKey = DrawingKeys.Key(row.Drawing), Title = row.Description,
                ProductLineId = line.Id, FolderId = drawFolders[row.Line].Id,
                CreatedByName = engineer.DisplayName, UpdatedByName = engineer.DisplayName,
            };
            drawing.Revisions.Add(new DrawingRevision
            {
                Seq = 1, Revision = "A", Status = RevisionStatus.Released, FileName = $"{row.Drawing}.pdf",
                StorageKey = key, ContentType = "application/pdf", Size = size, CreatedByName = engineer.DisplayName,
                StatusChangedAt = now, StatusChangedByName = engineer.DisplayName, Note = "Released for use at Riverton.",
            });
            db.Parts.Add(part);
            db.Drawings.Add(drawing);
            db.PartDrawingLinks.Add(new PartDrawingLink { PartId = part.Id, DrawingId = drawing.Id, LinkedByName = engineer.DisplayName, Method = "manual" });
            db.PartCustomers.Add(new PartCustomer { PartId = part.Id, CustomerId = customer.Id, AddedByName = engineer.DisplayName });
            parts[row.Number] = part;
        }
        db.PartAssemblies.Add(new PartAssembly
        {
            PartId = parts["FP-10001"].Id, OreillyPn = "XR-55001", NapaPn = "NX-44101", NissanPn = "NS-33001",
            SensenNumber = "DWG-10001", JinboPn = "JH-77001", TopNutPn = "FP-10004", SpringPn = "FP-10002",
            UpdatedByName = engineer.DisplayName,
        });
        await db.SaveChangesAsync(ct);

        async Task<Guid> Folder(params string[] path)
        {
            var (id, err) = await files.EnsureFolderPathAsync(null, path, actor);
            if (id is null) throw new InvalidOperationException(err ?? "Couldn't create a folder.");
            return id.Value;
        }

        var procedures = await Folder("ISO Compliance documents", "02_Procedures", "Procedures");
        var manual = await Folder("ISO Compliance documents", "01_Quality_Manual");
        var formsFolder = await Folder("ISO Compliance documents", "04_Forms");
        var valFolders = new Dictionary<string, Guid>();
        var devFolders = new Dictionary<string, Guid>();
        foreach (var name in lines.Keys)
        {
            valFolders[name] = await Folder("ISO Compliance documents", "06_Test_Data_Projects", "Validation Documents", name);
            devFolders[name] = await Folder("ISO Compliance documents", "06_Test_Data_Projects", "Development_Documents", name);
        }

        await AddFile(files, procedures, "PRO-GEN-901 - Document Control - Rev A.docx", DemoPapers.Procedure(
            "PRO-GEN-901", "Document control",
            "This procedure describes how controlled documents are written, approved, revised, and withdrawn.",
            ["Give the document a number from the register before the first draft is circulated.",
             "The engineer reviews the draft against the drawing and the work it supports.",
             "Approval is a typed name and the date. A new revision starts back at draft.",
             "People use the released revision. Superseded copies are marked and kept."]), actor, ct);
        await AddFile(files, procedures, "PRO-GEN-902 - Control of Nonconforming Output - Rev A.docx", DemoPapers.Procedure(
            "PRO-GEN-902", "Control of nonconforming output",
            "This procedure describes what happens when a part does not meet the drawing or the inspection plan.",
            ["Stop the lot and identify it so it cannot be mixed with accepted parts.",
             "Write an inspection request if one is not already open, and record the failed characteristic.",
             "Open a nonconformance from that inspection. Do not decide the disposition in the aisle.",
             "A corrective action follows when the same failure can happen again."]), actor, ct);
        await AddFile(files, procedures, "PRO-GEN-903 - Control of Measuring Equipment - Rev A.docx", DemoPapers.Procedure(
            "PRO-GEN-903", "Control of measuring equipment",
            "This procedure describes how gages are identified, calibrated, and kept out of use when they are due.",
            ["Each gage has an id on the equipment register and on the tool.",
             "Calibrate it before the due date. A gage past due is tagged and is not used.",
             "Record the result on the register. Do not change a past result.",
             "If a gage is found out of tolerance, review the inspections it was used on."]), actor, ct);

        var cal = await AddFile(files, manual, "LST-EQP-901 - Measuring Equipment Register - Rev A.xlsx", DemoPapers.EquipmentRegister(), actor, ct);
        var master = await AddFile(files, manual, "LST-GEN-901 - Document Register - Rev A.xlsx", DemoPapers.DocumentRegister(), actor, ct);
        await docs.SetGuidSettingAsync(EngDocSettings.ProceduresFolderKey, procedures);
        await docs.SetGuidSettingAsync(EngDocSettings.CalibrationFileKey, cal.Id);
        await docs.SetGuidSettingAsync(EngDocSettings.MasterDocumentsFileKey, master.Id);

        var columns = new[] { "Characteristic", "Specification", "Actual", "Result" };
        var valBytes = DemoPapers.BlankForm("FRM-VAL-901", "Incoming dimensional check", columns);
        var faiBytes = DemoPapers.BlankForm("FRM-VAL-902", "First article checklist", columns);
        var devBytes = DemoPapers.BlankForm("FRM-DEV-901", "Development trial log", new[] { "Trial", "Setup", "Observation", "Decision" });
        await AddFile(files, formsFolder, "FRM-VAL-901 - Incoming Dimensional Check - Rev A.xlsx", valBytes, actor, ct);
        await AddFile(files, formsFolder, "FRM-VAL-902 - First Article Checklist - Rev A.xlsx", faiBytes, actor, ct);
        await AddFile(files, formsFolder, "FRM-DEV-901 - Development Trial Log - Rev A.xlsx", devBytes, actor, ct);

        var valForm = await Blank(db, files, "Incoming dimensional check", FormKind.Validation, "Incoming", "FRM-VAL-901 - Incoming Dimensional Check - Rev A.xlsx", valBytes, actor, ct);
        var faiForm = await Blank(db, files, "First article checklist", FormKind.Fai, "First article", "FRM-VAL-902 - First Article Checklist - Rev A.xlsx", faiBytes, actor, ct);
        var devForm = await Blank(db, files, "Development trial log", FormKind.Development, "Development", "FRM-DEV-901 - Development Trial Log - Rev A.xlsx", devBytes, actor, ct);
        foreach (var line in lines.Values)
        {
            db.FormAssignments.Add(new FormAssignment { ProductLineId = line.Id, TemplateId = valForm.Id, AssignedByName = admin.DisplayName });
            db.FormAssignments.Add(new FormAssignment { ProductLineId = line.Id, TemplateId = faiForm.Id, AssignedByName = admin.DisplayName });
        }
        db.FormAssignments.Add(new FormAssignment { ProductLineId = lines["Brake Calipers"].Id, TemplateId = devForm.Id, AssignedByName = admin.DisplayName });
        await db.SaveChangesAsync(ct);

        var pumpWi = await Instruction(db, store, "WIN-GEN-901", "Fuel pump assembly", lines["Fuel Pumps"].Id, wiFolders["Fuel Pumps"].Id, "FP-10001",
            ["Check drawing DWG-10001 rev A is the released copy.",
             "Press the inlet strainer FP-10002 until it seats.",
             "Fit the outlet check valve FP-10004 and torque the outlet nut to 8 N m.",
             "Run the pump on the bench for 30 seconds. There should be no leak at the outlet.",
             "Write the result on the work order."], engineer, ct);
        await Instruction(db, store, "WIN-GEN-902", "Brake caliper assembly", lines["Brake Calipers"].Id, wiFolders["Brake Calipers"].Id, "BC-30001",
            ["Check drawing DWG-30001 rev A is the released copy.",
             "Clean the bore and fit the piston BC-30002 by hand. Do not hammer it.",
             "Install one pad clip BC-30003 on each ear.",
             "Stroke the piston and confirm it returns.",
             "Write the result on the work order."], engineer, ct);

        var shop = new WorkOrderType { Name = "Shop order", NameKey = "shop order", Prefix = "SHP", PrefixKey = "SHP", Kind = WoKind.Standard, Color = "blue", SortOrder = 1 };
        var repair = new WorkOrderType { Name = "Repair", NameKey = "repair", Prefix = "REP", PrefixKey = "REP", Kind = WoKind.Repair, Color = "orange", SortOrder = 2 };
        var fai = new WorkOrderType { Name = "First article", NameKey = "first article", Prefix = "FAI", PrefixKey = "FAI", Kind = WoKind.Fai, Color = "green", SortOrder = 3 };
        db.WorkOrderTypes.AddRange(shop, repair, fai);
        await db.SaveChangesAsync(ct);

        var open = await Order(db, shop, parts["WP-20001"], "Build coolant pump lot", WoStatus.New, customer.Name, site.Id, 24, null, null, false, admin, engineer.DisplayName, ct);
        open.DueDate = DateOnly.FromDateTime(now.AddDays(10));
        var busy = await Order(db, repair, parts["FP-10001"], "Repair fuel pump outlet seep", WoStatus.InWork, customer.Name, site.Id, 2, pumpWi, null, true, admin, engineer.DisplayName, ct);
        busy.StartedAt = now.AddHours(-5);
        busy.Findings = "Seep at the outlet nut after the first bench run.";
        busy.DueDate = DateOnly.FromDateTime(now.AddDays(4));
        db.WorkOrderCrew.Add(new WorkOrderCrew { WorkOrderId = busy.Id, UserId = tech.Id, UserName = tech.DisplayName, How = "claimed" });
        db.WorkOrderParts.Add(new WorkOrderPart { WorkOrderId = busy.Id, Seq = 1, PartNumber = "FP-10004", Description = "Outlet check valve", Quantity = 1, Notes = "Replace if the seat is nicked." });
        var done = await Order(db, fai, parts["BC-30001"], "First article front caliper", WoStatus.Closed, customer.Name, site.Id, 1, null, faiForm.Id, true, admin, engineer.DisplayName, ct);
        done.StartedAt = now.AddDays(-3);
        done.ClosedAt = now.AddDays(-1);
        done.ClosedById = tech.Id;
        done.ClosedByName = tech.DisplayName;
        done.CloseNote = "Measured to DWG-30001 rev A.";
        done.WorkCompleted = "First article measured to the drawing. Result pass.";
        done.FaiResult = FaiResults.Pass;
        done.FaiDisposition = FaiResults.Pass;
        done.FaiResultAt = done.ClosedAt;
        done.FaiResultByName = tech.DisplayName;
        done.SignedOffAt = done.ClosedAt;
        done.SignedOffById = engineer.Id;
        done.SignedOffByName = engineer.DisplayName;
        done.SignOffNote = "Accepted for the Riverton build.";
        var today = DateOnly.FromDateTime(now);
        db.FaiParts.AddRange(
            new FaiPart { PartNumber = "FP-10003", ProductLine = "Fuel Pumps", EstimatedArrival = today.AddDays(6), Status = FaiPartStatus.InTransit, CreatedAt = now.AddDays(-2), UpdatedAt = now.AddDays(-2) },
            new FaiPart { PartNumber = "WP-20002", ProductLine = "Water Pumps", Status = FaiPartStatus.ToBeShipped, CreatedAt = now.AddDays(-1), UpdatedAt = now.AddDays(-1) },
            new FaiPart { PartNumber = "BC-30002", ProductLine = "Brake Calipers", EstimatedArrival = today.AddDays(-3), FaiDueDate = today.AddDays(10), Status = FaiPartStatus.Received, CreatedAt = now.AddDays(-4), UpdatedAt = now },
            new FaiPart { PartNumber = done.PartNumber!, ProductLine = "Brake Calipers", EstimatedArrival = today.AddDays(-5), Status = FaiPartStatus.Completed, WorkOrderId = done.Id, CreatedAt = now.AddDays(-6), UpdatedAt = done.ClosedAt ?? now });
        await db.SaveChangesAsync(ct);

        var (filled, fillErr) = await forms.FillAsync(valForm, busy.Id, "06_Test_Data_Projects / Validation Documents / Fuel Pumps", actor, ct);
        if (filled is null) throw new InvalidOperationException(fillErr ?? "Couldn't fill the dimensional check.");
        filled.Status = FilledStatus.Submitted;
        filled.SubmittedAt = now.AddDays(-1);
        filled.SubmittedByName = tech.DisplayName;
        await db.SaveChangesAsync(ct);
        await CopyFileToFolder(db, store, files, filled.FileId, valFolders["Fuel Pumps"], actor, ct);

        var filledDevBytes = DemoPapers.FilledForm("FRM-DEV-901", "Development trial log", "BC-30003", "TRIAL-1001",
            ["Trial", "Setup", "Observation", "Decision"],
            [["1", "Clip on the pad ear, drawing DWG-30003", "Ear holds. No set after 20 cycles.", "Keep this section"]]);
        var devId = Guid.NewGuid();
        var devAdded = await files.AddOwnedAsync(FileScope.Filled, devId, null, "FRM-DEV-901 - Development Trial Log - Rev A.xlsx", new MemoryStream(filledDevBytes), actor, "Filled trial log", ct);
        if (devAdded.File is null) throw new InvalidOperationException(devAdded.Message ?? "Couldn't store the trial log.");
        var devFilled = new FilledForm
        {
            Id = devId, TemplateId = devForm.Id, FileId = devAdded.File.Id, TemplateVersion = 1,
            Reference = "06_Test_Data_Projects / Development_Documents / Brake Calipers",
            Status = FilledStatus.Draft, CreatedByName = engineer.DisplayName, UpdatedByName = engineer.DisplayName,
        };
        db.FilledForms.Add(devFilled);
        await db.SaveChangesAsync(ct);
        await CopyFileToFolder(db, store, files, devFilled.FileId, devFolders["Brake Calipers"], actor, ct);

        var inspPart = parts["FP-10002"];
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE inspection_requests IN SHARE ROW EXCLUSIVE MODE", ct);
        var inspBase = WorkOrderEndpoints.NumberBase("IR", inspPart.PartNumber, now);
        var insp = new InspectionRequest
        {
            Number = inspBase, NumberKey = inspBase.ToUpperInvariant(),
            PartId = inspPart.Id, PartNumber = inspPart.PartNumber, PartDescription = inspPart.Description,
            Quantity = 8, Reason = "Outlet bore is over the drawing.", Requirement = "DWG-10002 rev A, outlet bore 18.00 +/- 0.10 mm.",
            RequestedDate = DateOnly.FromDateTime(now), Priority = "High", Status = InspStatus.Done,
            RequestedById = admin.Id, RequestedByName = admin.DisplayName, AssignedUserId = tech.Id, AssignedUserName = tech.DisplayName,
            SiteId = site.Id, InspectionType = "Incoming", Lot = "LOT-10002", LotSize = 40, SampleSize = 8,
            DefectsFound = 3, MajorDefects = 3, InspectionResult = "Rejected", UpdatedByName = tech.DisplayName,
        };
        db.InspectionRequests.Add(insp);
        db.InspectionReportLines.Add(new InspectionReportLine
        {
            InspectionRequestId = insp.Id, Seq = 1, Parameter = "Outlet bore", Specification = "18.00 +/- 0.10 mm",
            Actual = "18.42 mm", Result = "Fail",
        });
        await db.SaveChangesAsync(ct);

        var ncrNumber = await NcrEndpoints.NextNumberAsync(db);
        var ncr = new NcrRecord
        {
            Number = ncrNumber, NumberKey = ncrNumber.ToUpperInvariant(),
            PartId = inspPart.Id, PartNumber = inspPart.PartNumber, PartDescription = inspPart.Description,
            DrawingId = await db.PartDrawingLinks.Where(l => l.PartId == inspPart.Id).Select(l => l.DrawingId).FirstAsync(ct),
            QuantityAffected = 3, Found = "Outlet bore, spec 18.00 +/- 0.10 mm, actual 18.42 mm, Fail",
            FoundByName = tech.DisplayName, FoundOn = NcrRaise.Today(),
            SourceType = NcrRaise.Inspection, SourceId = insp.Id, InspectionRequestId = insp.Id,
            Status = "Open", CreatedById = admin.Id, CreatedByName = admin.DisplayName, UpdatedByName = admin.DisplayName,
        };
        db.NcrRecords.Add(ncr);
        await db.SaveChangesAsync(ct);

        var capaNumber = QmsRules.NextNumber("CAPA", QmsRules.LocalYear(), []);
        var capa = new CapaRecord
        {
            Number = capaNumber, NumberKey = capaNumber.ToUpperInvariant(),
            Title = "Outlet bore oversize on the inlet strainer", Kind = "Corrective", Source = "NCR", Severity = "Major",
            PartId = inspPart.Id, PartNumber = inspPart.PartNumber, NcrId = ncr.Id, SupplierId = supplier.Id, CustomerId = customer.Id,
            Team = "Priya Shah, Luis Ortega",
            Problem = "Three pieces in lot LOT-10002 measured 18.42 mm on the outlet bore. The drawing allows 18.10 mm.",
            Containment = "The lot is on hold at Riverton. Accepted pieces from earlier lots stay in stock.",
            RootCauseMethod = "5 Why",
            RootCause = "The finish ream was set long after a tool change and was not checked on the first piece.",
            OwnerName = engineer.DisplayName, OwnerId = engineer.Id, DueDate = DateOnly.FromDateTime(now.AddDays(21)),
            Status = "In progress", CreatedById = admin.Id, CreatedByName = admin.DisplayName, UpdatedByName = engineer.DisplayName,
        };
        db.CapaRecords.Add(capa);
        db.CapaActions.Add(new CapaAction
        {
            CapaId = capa.Id, Kind = "Containment", Description = "Hold lot LOT-10002 and sort the remaining pieces to the drawing.",
            OwnerName = tech.DisplayName, DueDate = DateOnly.FromDateTime(now.AddDays(2)), Status = "Done", DoneAt = now, SortOrder = 1,
        });
        db.CapaActions.Add(new CapaAction
        {
            CapaId = capa.Id, Kind = "Corrective", Description = "Add a first-piece bore check to the strainer work before the lot runs.",
            OwnerName = engineer.DisplayName, DueDate = DateOnly.FromDateTime(now.AddDays(14)), Status = "Open", SortOrder = 2,
        });
        await db.SaveChangesAsync(ct);

        var year = QmsRules.LocalYear();
        var apqpNo = QmsRules.NextNumber("APQP", year, []);
        var apqp = new ApqpProject
        {
            Number = apqpNo, NumberKey = apqpNo.ToUpperInvariant(), Title = "Fuel pump launch",
            PartId = parts["FP-10001"].Id, PartNumber = "FP-10001", CustomerId = customer.Id, CustomerName = customer.Name,
            LeadName = engineer.DisplayName, TargetLaunch = new DateOnly(year + 1, 3, 1),
            Scope = "New electric fuel pump for Northline Fleet Parts. Drawing DWG-10001 rev A.",
            Phase = "Process design", CreatedByName = engineer.DisplayName, UpdatedByName = engineer.DisplayName,
        };
        db.Set<ApqpProject>().Add(apqp);
        var ppapNo = QmsRules.NextNumber("PPAP", year, []);
        db.Set<PpapSubmission>().Add(new PpapSubmission
        {
            Number = ppapNo, NumberKey = ppapNo.ToUpperInvariant(), PartId = parts["FP-10001"].Id, PartNumber = "FP-10001",
            PartRevision = "A", ApqpProjectId = apqp.Id, CustomerId = customer.Id, CustomerName = customer.Name,
            Level = 2, Reason = "New part", ElementsDone = "design-records,dimensional,psw", Status = "Draft",
            CreatedByName = engineer.DisplayName, UpdatedByName = engineer.DisplayName,
        });
        var pfmeaNo = QmsRules.NextNumber("PFMEA", year, []);
        var pfmea = new Pfmea
        {
            Number = pfmeaNo, NumberKey = pfmeaNo.ToUpperInvariant(), Title = "Fuel pump assembly",
            PartId = parts["FP-10001"].Id, PartNumber = "FP-10001", Revision = "A",
            Team = "Luis Ortega, Priya Shah", NextReview = new DateOnly(year + 1, 1, 15), Status = "Draft",
            CreatedByName = engineer.DisplayName, UpdatedByName = engineer.DisplayName,
        };
        db.Set<Pfmea>().Add(pfmea);
        var line1 = new PfmeaLine
        {
            PfmeaId = pfmea.Id, Seq = 1, ProcessStep = "Press inlet strainer", Function = "Keep debris out of the pump",
            FailureMode = "Strainer not seated", Effect = "Debris reaches the impeller", Severity = 7, Classification = "SC",
            Cause = "Press stop set short", PreventionControls = "Stop block checked at the start of the shift", Occurrence = 3,
            DetectionControls = "Seating height check", Detection = 4, RecommendedAction = "Add the seating height to the work instruction.",
            Responsible = engineer.DisplayName,
        };
        var line2 = new PfmeaLine
        {
            PfmeaId = pfmea.Id, Seq = 2, ProcessStep = "Torque outlet nut", Function = "Seal the outlet",
            FailureMode = "Under-torque", Effect = "Leak at the outlet on the bench run", Severity = 6, Classification = "none",
            Cause = "Wrench left on the previous setting", PreventionControls = "Torque wrench GAGE-1002 set before the lot", Occurrence = 4,
            DetectionControls = "Bench leak run", Detection = 3, Responsible = tech.DisplayName,
        };
        if (PlanningRules.Score(line1) is not null || PlanningRules.Score(line2) is not null)
            throw new InvalidOperationException("A demo PFMEA line could not be scored.");
        db.Set<PfmeaLine>().AddRange(line1, line2);
        var cpNo = QmsRules.NextNumber("CP", year, []);
        var plan = new ControlPlan
        {
            Number = cpNo, NumberKey = cpNo.ToUpperInvariant(), Title = "Fuel pump assembly",
            PartId = parts["FP-10001"].Id, PartNumber = "FP-10001", PfmeaId = pfmea.Id, Phase = "Production", Revision = "A",
            KeyContact = engineer.DisplayName, ProcessFlowReference = "WIN-GEN-901", Status = "Draft",
            CreatedByName = engineer.DisplayName, UpdatedByName = engineer.DisplayName,
        };
        db.Set<ControlPlan>().Add(plan);
        db.Set<ControlPlanLine>().Add(new ControlPlanLine
        {
            ControlPlanId = plan.Id, Seq = 1, OperationNo = "20", ProcessStep = "Press inlet strainer",
            MachineTooling = "Arbor press", Characteristic = "Seating height", CharacteristicType = "Product",
            SpecialCharacteristic = line1.Classification, Specification = "Flush to 0.20 mm below the face",
            MeasurementMethod = "Digital caliper GAGE-1001", SampleSize = "3", Frequency = "Start of lot and every 2 hours",
            ControlMethod = "Check sheet", ReactionPlan = "Stop the lot and reset the press stop.", Responsible = tech.DisplayName,
            PfmeaLineId = line1.Id,
        });

        var definition = new FormDefinition
        {
            Sections = [new FormSection { Key = "check", Title = "Shop check", Columns = 1 }],
            Fields =
            [
                new FormField { Key = "part_no", Label = "Part number", Type = "text", Section = "check", Required = true },
                new FormField { Key = "result", Label = "Result", Type = "passfail", Section = "check", Required = true },
                new FormField { Key = "notes", Label = "Notes", Type = "longtext", Section = "check" },
            ],
        };
        var definitionJson = FormDefinitions.Serialize(definition);
        FormDefinitions.Parse(definitionJson);
        var design = new FormDesign
        {
            DocumentId = "FRM-GEN-901", Title = "Shop floor check", TitleKey = "shop floor check",
            Category = "Inspection", Description = "A short check used on the bench.",
            RecordPrefix = "CHK", Status = DesignStatus.Released, DraftJson = definitionJson, CurrentVersion = 1, Rev = "A",
            ReleasedAt = now, ApprovedByName = engineer.DisplayName, CreatedByName = engineer.DisplayName, UpdatedByName = engineer.DisplayName,
        };
        var version = new FormDesignVersion
        {
            DesignId = design.Id, Number = 1, DocumentId = "FRM-GEN-901", Rev = "A", Title = design.Title,
            DefinitionJson = definitionJson, ChangeDescription = "First release of the shop check.",
            ApprovedByName = engineer.DisplayName, ApprovedByUserId = engineer.Id,
        };
        db.FormDesigns.Add(design);
        db.FormDesignVersions.Add(version);
        db.FormEntries.Add(new FormEntry
        {
            DesignId = design.Id, VersionId = version.Id, RecordPrefix = "CHK", Year = year, Seq = 1, RecordNo = $"CHK-{year}-001",
            PartId = parts["FP-10001"].Id, DrawingId = await db.PartDrawingLinks.Where(l => l.PartId == parts["FP-10001"].Id).Select(l => (Guid?)l.DrawingId).FirstAsync(ct),
            Reference = "Bench check", DataJson = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["part_no"] = "FP-10001", ["result"] = "pass", ["notes"] = "Checked against drawing DWG-10001 rev A.",
            }),
            Status = FilledStatus.Draft, CreatedByName = tech.DisplayName, UpdatedByName = tech.DisplayName,
        });

        var packet = new DevelopmentPacket
        {
            PartNumber = "WP-20901", PartKey = "wp-20901", Description = "Prototype coolant impeller",
            ProductLineId = lines["Water Pumps"].Id, Status = "Open",
            CreatedById = engineer.Id, CreatedByName = engineer.DisplayName, UpdatedByName = engineer.DisplayName,
        };
        db.DevelopmentPackets.Add(packet);
        db.DevelopmentNotes.Add(new DevelopmentNote
        {
            PacketId = packet.Id, Text = "Trial balance passed. The housing fit on WP-20003 is still open.",
            AuthorId = engineer.Id, AuthorName = engineer.DisplayName,
        });
        await db.SaveChangesAsync(ct);
    }

    static string? CrossRefs(string line, string number)
    {
        var n = number[^2..];
        var values = line == "Fuel Pumps"
            ? new Dictionary<string, string>
            {
                ["orNumber"] = $"XR-55{n}", ["napaPn"] = $"NX-44{n}", ["cross"] = $"CX-10{n}",
                ["jhPn"] = $"JH-77{n}", ["linyiPn"] = $"LY-88{n}", ["boxSize"] = "160 x 70 x 70 mm",
            }
            : new Dictionary<string, string>
            {
                ["orNumber"] = $"XR-66{n}", ["napaUs"] = $"NU-22{n}", ["keyApplication"] = line == "Water Pumps" ? "Cooling circuit" : "Front axle",
                ["position"] = "Front", ["linyiPn"] = $"LY-99{n}",
            };
        return PartNumbers.Write(values);
    }

    static Role Role(string name, string description, IEnumerable<string> permissions)
    {
        var role = new Role { Name = name, Description = description };
        role.Permissions = permissions.Distinct().Select(p => new RolePermission { RoleId = role.Id, Permission = p }).ToList();
        return role;
    }

    static User User(string name, string email, string password, Role role, IPasswordHasher<User> hasher)
    {
        var user = new User { DisplayName = name, Email = email.Trim().ToLowerInvariant() };
        user.PasswordHash = hasher.HashPassword(user, password);
        user.Roles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        return user;
    }

    static string Secret(IServiceProvider sp, string key)
    {
        var set = DemoMode.Read(sp.GetRequiredService<IConfiguration>(), key);
        if (set is null) return Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
        if (Validate.Password(set) is not null)
            throw new InvalidOperationException($"{key} must be at least 10 characters when it is set.");
        return set;
    }

    static async Task<(string Key, long Size)> Put(IFileStore store, byte[] bytes, string type, CancellationToken ct)
    {
        var key = StorageKeys.New();
        await store.PutAsync(key, new MemoryStream(bytes), type, ct);
        return (key, bytes.Length);
    }

    static async Task<StoredFile> AddFile(FileService files, Guid folderId, string name, byte[] bytes, Actor actor, CancellationToken ct)
    {
        var added = await files.AddAsync(folderId, name, new MemoryStream(bytes), AddMode.New, actor, "Initial release", ct);
        if (added.File is null) throw new InvalidOperationException(added.Message ?? $"Couldn't store {name}.");
        return added.File;
    }

    static async Task<FormTemplate> Blank(TorqdDb db, FileService files, string title, string kind, string category, string fileName, byte[] bytes, Actor actor, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var added = await files.AddOwnedAsync(FileScope.Form, id, null, fileName, new MemoryStream(bytes), actor, "Blank form", ct);
        if (added.File is null) throw new InvalidOperationException(added.Message ?? $"Couldn't store {fileName}.");
        var t = new FormTemplate
        {
            Id = id, Title = title, TitleKey = title.ToLowerInvariant(), Kind = kind, Category = category,
            Description = title, FileId = added.File.Id, CreatedByName = actor.Name, UpdatedByName = actor.Name,
        };
        db.FormTemplates.Add(t);
        await db.SaveChangesAsync(ct);
        return t;
    }

    static async Task<Guid> Instruction(TorqdDb db, IFileStore store, string number, string title, Guid lineId, Guid folderId, string part, IReadOnlyList<string> steps, User engineer, CancellationToken ct)
    {
        var bytes = DemoPapers.WorkInstruction(number, title, part, steps);
        var (key, size) = await Put(store, bytes, FileNames.ContentType($"{number}.docx"), ct);
        var wi = new WorkInstruction
        {
            Number = number, NumberKey = number.ToLowerInvariant(), Title = title, ProductLineId = lineId, FolderId = folderId,
            Status = WiStatus.Released, InstructionType = "Repair Work Instruction", DocumentType = "Engineering document",
            ApprovedByName = engineer.DisplayName, ApprovedAt = DateTime.UtcNow, ApprovalSignature = engineer.DisplayName,
            ApprovalMeaning = "Approved for release", ApprovedRevision = "A",
            CreatedByName = engineer.DisplayName, UpdatedByName = engineer.DisplayName,
        };
        wi.Revisions.Add(new WorkInstructionRevision
        {
            Seq = 1, Revision = "A", FileName = $"{number} - {title} - Rev A.docx", StorageKey = key,
            ContentType = FileNames.ContentType($"{number}.docx"), Size = size, CreatedByName = engineer.DisplayName,
        });
        db.WorkInstructions.Add(wi);
        await db.SaveChangesAsync(ct);
        return wi.Id;
    }

    static async Task<WorkOrder> Order(TorqdDb db, WorkOrderType type, Part part, string title, string status, string customer, Guid siteId, int qty, Guid? wi, Guid? form, bool signOff, User admin, string by, CancellationToken ct)
    {
        var w = new WorkOrder
        {
            TypeId = type.Id, Title = title, Status = status, Customer = customer, Quantity = qty, SiteId = siteId,
            PartId = part.Id, PartNumber = part.PartNumber, PartDescription = part.Description, ProductLineId = part.ProductLineId,
            WorkInstructionId = wi, ValidationFormId = form, SignOffRequired = signOff, Priority = "Normal",
            CreatedById = admin.Id, CreatedByName = admin.DisplayName, UpdatedByName = admin.DisplayName,
        };
        await WorkOrderEndpoints.NumberAsync(db, w, type);
        db.WorkOrders.Add(w);
        await db.SaveChangesAsync(ct);
        var drawingId = await db.PartDrawingLinks.Where(l => l.PartId == part.Id).Select(l => l.DrawingId).FirstAsync(ct);
        w.DrawingId = drawingId;
        await WorkOrderEndpoints.PersistDrawingLinksAsync(db, w, by);
        await db.SaveChangesAsync(ct);
        return w;
    }

    static async Task CopyFileToFolder(TorqdDb db, IFileStore store, FileService files, Guid fileId, Guid folderId, Actor actor, CancellationToken ct)
    {
        var file = await db.Files.AsNoTracking().FirstAsync(f => f.Id == fileId, ct);
        var ver = await db.FileVersions.AsNoTracking().FirstAsync(v => v.FileId == file.Id && v.Number == file.CurrentVersion, ct);
        await using var src = await store.OpenReadAsync(ver.StorageKey, ct);
        var ms = new MemoryStream();
        await src.CopyToAsync(ms, ct);
        ms.Position = 0;
        var added = await files.AddAsync(folderId, file.Name, ms, AddMode.New, actor, "Copy kept with the product line", ct);
        if (added.File is null) throw new InvalidOperationException(added.Message ?? "Couldn't copy a document into its folder.");
    }
}
