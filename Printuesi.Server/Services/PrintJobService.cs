using Microsoft.EntityFrameworkCore;
using Printuesi.Server.Data;
using Printuesi.Server.Entities;
using Printuesi.Server.Enums;
using Printuesi.Server.Helpers;

namespace Printuesi.Server.Services
{
    public class PrintJobService : PrintJobService_Interface
    {
        private readonly ApplicationDbContext _db;
        private readonly OrderScanService_Interface _orderScan;
        private readonly PdfService_Interface _pdfService;
        private readonly PrinterService_Interface _printerService;
        private readonly IConfiguration _config;
        private readonly ILogger<PrintJobService> _logger;
        private readonly IWebHostEnvironment _env;

        private readonly string _labelsBasePath;
        private readonly string _outputBasePath;
        private readonly string _driversBasePath;

        // Mini and Rrethi are problematic, so test print is mandatory for them.
        // Normale and Prodhim can also test, but it is optional.
        private static readonly PaperSize[] TestPrintRequired =
        {
            PaperSize.Mini,
            PaperSize.Rrethi
        };

        public PrintJobService(
            ApplicationDbContext db,
            OrderScanService_Interface orderScan,
            PdfService_Interface pdfService,
            PrinterService_Interface printerService,
            IConfiguration config,
            ILogger<PrintJobService> logger,
            IWebHostEnvironment env)
        {
            _db = db;
            _orderScan = orderScan;
            _pdfService = pdfService;
            _printerService = printerService;
            _config = config;
            _logger = logger;
            _env = env;


            var webRootPath = env.WebRootPath
                ?? Path.Combine(env.ContentRootPath, "wwwroot");

            _labelsBasePath = config["Labels:BasePath"]
                ?? Path.Combine(webRootPath, "labels");

            _outputBasePath = Path.Combine(webRootPath, "labels_output");

            var configuredDriverBasePath = config["Drivers:BasePath"];

            _driversBasePath = string.IsNullOrWhiteSpace(configuredDriverBasePath)
                ? Path.Combine(webRootPath, "drivers")
                : Path.IsPathRooted(configuredDriverBasePath)
                    ? configuredDriverBasePath
                    : Path.Combine(webRootPath, configuredDriverBasePath);

            // Generated PDFs must be stored in a writable directory.
            Directory.CreateDirectory(_outputBasePath);

            // Driver files may be stored on a read-only volume.
            // Do not attempt to create their directory for every API request.
            if (!Directory.Exists(_driversBasePath))
            {
                _logger.LogWarning(
                    "Printer drivers directory does not exist: {Path}",
                    _driversBasePath);
            }

        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 1: Create job from order PDF
        // ─────────────────────────────────────────────────────────────────────

        public async Task<PrintJobResponse> CreateFromOrderAsync(IFormFile orderPdf, string createdByUserID, bool includeRrethi = false)
        {
            var scanResult = await _orderScan.ScanOrderAsync(orderPdf);

            if (!scanResult.Items.Any())
            {
                throw new InvalidOperationException(
                    "No recognizable products found in the order PDF. " +
                    $"Unrecognized codes: {string.Join(", ", scanResult.UnrecognizedCodes)}");
            }

            var client = await _db.Clients.FirstOrDefaultAsync(c =>
                c.Name.ToLower() == scanResult.ClientName.ToLower());

            if (client == null)
            {
                throw new InvalidOperationException(
                    $"Client '{scanResult.ClientName}' not found in database. " +
                    "Please create the client first.");
            }

            var productionDate = DateTime.UtcNow;
            var lotNumber = LotNumberHelper.Generate(productionDate);

            var job = new PrintJobs
            {
                PrintJobID = ID_Generator.PrintJob(),
                ClientID = client.ClientID,
                Status = Status.Pending,
                CreatedAt = productionDate,
                CompletedAt = null,
                CreatedBy = createdByUserID,
                Notes = $"Order scanned: {orderPdf.FileName}"
            };

            _db.PrintJobs.Add(job);

            foreach (var item in scanResult.Items)
            {
				var template = await _db.LabelTemplates.FirstOrDefaultAsync(t =>
                    t.ClientID == client.ClientID &&
                    t.PaperSize == item.PaperSize);

                var offsetMonths = template?.ExpiryOffsetMonths > 0
                    ? template.ExpiryOffsetMonths
                    : 12;

                var expiryDate = productionDate.AddMonths(offsetMonths);

                var dateFormat = string.IsNullOrWhiteSpace(template?.DateFormat)
                    ? "dd/MM/yyyy"
                    : template.DateFormat;

                var expiryFormatted = expiryDate.ToString(dateFormat);

                var obj = new PrintJobObjects
                {
                    PrintJobObjectID = ID_Generator.PrintJobObject(),
                    PrintJobID = job.PrintJobID,
                    ProductCode = item.ProductCode,
                    LabelID = template?.LabelID,
                    Quantity_Requested = item.Quantity,
                    Quantity_Printed = 0,
					Expiry_Date = expiryFormatted,
                    Lot_Num = lotNumber,
                    Status = Status.Pending
                };

                _db.PrintJobObjects.Add(obj);

                _logger.LogInformation(
                    "Added {Code} × {Qty} | {Size} | Expiry: {Expiry} | Lot: {Lot}",
                    item.ProductCode,
                    item.Quantity,
                    item.PaperSize,
                    expiryFormatted,
                    lotNumber);
            }

			if (includeRrethi && _config.GetValue<bool>("RrethiPrinting:Enabled"))
			{
				var totalPieces = scanResult.Items.Sum(x => x.Quantity);
				var multiplier = _config.GetValue<int?>("RrethiPrinting:MultiplierPerPiece") ?? 1;
				var rrethiQuantity = totalPieces * multiplier;

				if (rrethiQuantity > 0)
				{
					var rrethiProductCode = _config["RrethiPrinting:ProductCode"] ?? "RRETHI";

					var rrethiTemplate = await _db.LabelTemplates.FirstOrDefaultAsync(t =>
						t.ClientID == client.ClientID &&
						t.PaperSize == PaperSize.Rrethi);

					var rrethiObj = new PrintJobObjects
					{
						PrintJobObjectID = ID_Generator.PrintJobObject(),
						PrintJobID = job.PrintJobID,
						ProductCode = rrethiProductCode,
						LabelID = rrethiTemplate?.LabelID,
						Quantity_Requested = rrethiQuantity,
						Quantity_Printed = 0,
						Expiry_Date = string.Empty,
						Lot_Num = string.Empty,
						Status = Status.Pending
					};

					_db.PrintJobObjects.Add(rrethiObj);

					_logger.LogInformation(
						"Added Rrethi labels × {Qty} for PrintJob {JobID}",
						rrethiQuantity,
						job.PrintJobID);
				}
			}

			await _db.SaveChangesAsync();

            _logger.LogInformation(
                "PrintJob {JobID} created for {Client}",
                job.PrintJobID,
                client.Name);

            var savedJob = await _db.PrintJobs
                .Include(j => j.PrintJobObjects)
                    .ThenInclude(o => o.LabelTemplate)
                .Include(j => j.Client)
                .FirstOrDefaultAsync(j => j.PrintJobID == job.PrintJobID);

            if (savedJob == null)
                throw new InvalidOperationException($"Created print job '{job.PrintJobID}' could not be reloaded.");

            var response = await BuildResponseFromDb(savedJob);
            response.UnrecognizedProducts = scanResult.UnrecognizedCodes;

            return response;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 2: Get job
        // ─────────────────────────────────────────────────────────────────────

        public async Task<PrintJobResponse?> GetPrintJobAsync(string printJobID)
        {
            var job = await _db.PrintJobs
                .Include(j => j.PrintJobObjects)
                    .ThenInclude(o => o.LabelTemplate)
                .Include(j => j.Client)
                .FirstOrDefaultAsync(j => j.PrintJobID == printJobID);

            if (job == null)
                return null;

            return await BuildResponseFromDb(job);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 3: User confirms paper changed
        // This sends the driver and stores current paper state.
        // It does NOT print.
        // ─────────────────────────────────────────────────────────────────────

        public async Task<PrintGroupResult> ConfirmPaperChangeAsync(string printJobID, PaperSize paperSize)
        {
            var job = await LoadJob(printJobID);

            var result = new PrintGroupResult
            {
                PaperSize = paperSize
            };

            var printerOnline = await _printerService.TestConnectionAsync();

            if (!printerOnline)
            {
                result.Success = false;
                result.Errors.Add("Printer is offline. Please check the connection.");
                result.Message = "Printer is offline.";
                return result;
            }

            await SendDriver(paperSize, result);

            if (result.Errors.Any())
            {
                result.Success = false;
                result.Message = $"Failed to prepare {paperSize} paper.";
                return result;
            }

            var printerState = await GetOrCreatePrinterState();
            printerState.CurrentPaperSize = paperSize;
            printerState.LastUpdated = DateTime.UtcNow;

			_db.PrinterState.Update(printerState);

			// If the paper is confirmed again, old test result should no longer count.
			ClearTestPrinted(printJobID, paperSize);

            await _db.SaveChangesAsync();

            result.Success = true;
            result.NeedsPaperChange = false;
            result.NeedsTestConfirm = TestPrintRequired.Contains(paperSize);

            result.Message = TestPrintRequired.Contains(paperSize)
                ? $"{paperSize} paper confirmed. Driver sent. Test print is required before starting the group."
                : $"{paperSize} paper confirmed. Driver sent. Test print is optional; you may start the group.";

            return result;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 4: Optional/mandatory test print
        // Mini/Rrethi: mandatory before StartGroup
        // Normale/Prodhim: optional
        // Test print does NOT count as production.
        // ─────────────────────────────────────────────────────────────────────

        public async Task<PrintGroupResult> PrintTestAsync(string printJobID, PaperSize paperSize, string? kg = null)
        {
            var job = await LoadJob(printJobID);

            var result = new PrintGroupResult
            {
                PaperSize = paperSize
            };

            if (!ValidateKgIfRequired(job, kg, result))
                return result;

            var printerOnline = await _printerService.TestConnectionAsync();

            if (!printerOnline)
            {
                result.Success = false;
                result.Errors.Add("Printer is offline. Please check the connection.");
                result.Message = "Printer is offline.";
                return result;
            }

            var printerState = await GetOrCreatePrinterState();

            if (printerState.CurrentPaperSize != paperSize)
            {
                result.Success = false;
                result.NeedsPaperChange = true;
                result.Message = $"Please confirm {paperSize} paper first.";
                return result;
            }

            var itemsForGroup = GetPendingItems(job, paperSize);

            if (!itemsForGroup.Any())
                throw new InvalidOperationException($"No pending items for {paperSize}.");

            var firstItem = itemsForGroup.First();

            var prepared = await EnsureFilledPdfAsync(job, paperSize, firstItem, result, kg);

            if (!prepared)
                return result;

            var outputPath = GetOutputPath(job, paperSize, firstItem.PrintJobObjectID);

            var sent = await _printerService.SendFileLprAsync(outputPath);

            if (!sent)
            {
                result.Success = false;
                result.ItemsFailed++;
                result.Errors.Add($"Failed to send test copy for {firstItem.ProductCode}");
                result.Message = "Test print failed.";
                return result;
            }

            MarkTestPrinted(printJobID, paperSize);

            job.Status = Status.In_progress;
            _db.PrintJobs.Update(job);
            await _db.SaveChangesAsync();

            result.Success = true;
            result.ItemsPrinted = 1;
            result.NeedsPaperChange = false;
            result.NeedsTestConfirm = false;

            result.Message = TestPrintRequired.Contains(paperSize)
                ? $"Test label sent for {firstItem.ProductCode}. If alignment is good, click 'Nis grupin'."
                : $"Optional test label sent for {firstItem.ProductCode}. You may now start the group.";

            return result;
        }
        public async Task<PrintGroupResult> ConfirmTestPrintAsync(string printJobID, PaperSize paperSize, string? kg = null)
        {
            return await StartGroupAsync(printJobID, paperSize, kg);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Step 5: Start production group
        // Mini/Rrethi require a previous successful test.
        // Normale/Prodhim can start directly after paper confirmation.
        // ─────────────────────────────────────────────────────────────────────

        public async Task<PrintGroupResult> StartGroupAsync(string printJobID, PaperSize paperSize, string? kg = null)
        {
            var job = await LoadJob(printJobID);

            var result = new PrintGroupResult
            {
                PaperSize = paperSize
            };

            if (!ValidateKgIfRequired(job, kg, result))
                return result;

            var printerOnline = await _printerService.TestConnectionAsync();

            if (!printerOnline)
            {
                result.Success = false;
                result.Errors.Add("Printer is offline. Please check the connection.");
                result.Message = "Printer is offline.";
                return result;
            }

            var printerState = await GetOrCreatePrinterState();

            if (printerState.CurrentPaperSize != paperSize)
            {
                result.Success = false;
                result.NeedsPaperChange = true;
                result.Message = $"Please load {paperSize} paper and click 'Kam ndërruar letrën' first.";
                return result;
            }

            if (TestPrintRequired.Contains(paperSize) && !HasTestPrinted(printJobID, paperSize))
            {
                result.Success = false;
                result.NeedsTestConfirm = true;
                result.Message = $"{paperSize} requires a test print before starting the group.";
                return result;
            }

            return await ExecuteGroup(job, paperSize, result, kg);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Other methods
        // ─────────────────────────────────────────────────────────────────────

        public async Task<List<PrintJobResponse>> GetAllPrintJobsAsync(Status? status = null)
        {
            var query = _db.PrintJobs
                .Include(j => j.PrintJobObjects)
                    .ThenInclude(o => o.LabelTemplate)
                .Include(j => j.Client)
                .AsQueryable();

            if (status.HasValue)
                query = query.Where(j => j.Status == status.Value);

            var jobs = await query
                .OrderByDescending(j => j.CreatedAt)
                .ToListAsync();

            var responses = new List<PrintJobResponse>();

            foreach (var job in jobs)
                responses.Add(await BuildResponseFromDb(job));

            return responses;
        }

        public async Task<bool> CancelPrintJobAsync(string printJobID)
        {
            var job = await _db.PrintJobs.FirstOrDefaultAsync(j => j.PrintJobID == printJobID);

            if (job == null)
                return false;

            if (job.Status == Status.Completed)
                throw new InvalidOperationException("Cannot cancel a completed job.");

            job.Status = Status.Cancelled;

            _db.PrintJobs.Update(job);
            await _db.SaveChangesAsync();

            return true;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Core execution
        // ─────────────────────────────────────────────────────────────────────

        private async Task<PrintGroupResult> ExecuteGroup(
            PrintJobs job,
            PaperSize paperSize,
            PrintGroupResult result,
            string? kg)
        {
            job.Status = Status.In_progress;
            _db.PrintJobs.Update(job);
            await _db.SaveChangesAsync();

            var itemsForGroup = GetPendingItems(job, paperSize);

            if (!itemsForGroup.Any())
                throw new InvalidOperationException($"No pending items for {paperSize}.");

			foreach (var item in itemsForGroup)
			{
				if (await StopWasRequestedAsync(job.PrintJobID))
				{
					result.Success = false;
					result.Message = "Printing stopped by user.";
					return result;
				}

				var prepared = await EnsureFilledPdfAsync(job, paperSize, item, result, kg);

				if (!prepared)
				{
					result.ItemsFailed++;
					continue;
				}

				var outputPath = GetOutputPath(job, paperSize, item.PrintJobObjectID);

				var copiesRemaining = Math.Max(0, item.Quantity_Requested - item.Quantity_Printed);
				var sentCopies = 0;

				for (var copy = 0; copy < copiesRemaining; copy++)
				{
					if (await StopWasRequestedAsync(job.PrintJobID))
					{
						result.Success = false;
						result.Message = "Printing stopped by user.";
						return result;
					}

					var sent = await _printerService.SendFileLprAsync(outputPath);

					if (sent)
					{
						sentCopies++;
						result.ItemsPrinted++;
					}
					else
					{
						result.Errors.Add($"Failed to send copy {copy + 1} of {item.ProductCode}");
					}
				}

				item.Quantity_Printed += sentCopies;

				if (item.Quantity_Printed >= item.Quantity_Requested)
				{
					item.Quantity_Printed = item.Quantity_Requested;
					item.Status = Status.Completed;
				}

				_db.PrintJobObjects.Update(item);
				await _db.SaveChangesAsync();
			}

			await FinalizeJob(job, result);

            result.Success = result.ItemsFailed == 0 && !result.Errors.Any();

            if (result.Success && string.IsNullOrWhiteSpace(result.Message))
                result.Message = "Group printed successfully.";

            return result;
        }

        private async Task<bool> EnsureFilledPdfAsync(
        PrintJobs job,
        PaperSize paperSize,
        PrintJobObjects item,
        PrintGroupResult result,
        string? kg = null)
        {
            var outputPath = GetOutputPath(job, paperSize, item.PrintJobObjectID);

            var normalizedKg = NormalizeKg(kg);

            // If KG is provided, regenerate the temporary PDF.
            // This prevents printing an old cached file with the wrong KG.
            if (File.Exists(outputPath) && string.IsNullOrWhiteSpace(normalizedKg))
                return true;

            if (File.Exists(outputPath) && !string.IsNullOrWhiteSpace(normalizedKg))
                File.Delete(outputPath);

            if (File.Exists(outputPath))
                return true;

            var templatePath = ResolveTemplatePath(job.Client.Name, item);

            if (string.IsNullOrEmpty(templatePath))
            {
                result.Success = false;
                result.Errors.Add($"Label file not found for {item.ProductCode} ({item.PrintJobObjectID})");
                result.Message = $"Label file not found for {item.ProductCode}.";
                return false;
            }

			if (paperSize == PaperSize.Rrethi)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
				File.Copy(templatePath, outputPath, overwrite: true);
				return true;
			}

			var useWhiteText = ClientUsesWhiteText(job.Client.Name);

            var filled = await _pdfService.FillPdfPlaceholdersAsync(
                templatePath,
                new Dictionary<string, string>
                {
                    { "EXP", item.Expiry_Date  },
                    { "LOT", item.Lot_Num ?? string.Empty }
                },
                outputPath,
                useWhiteText);

            if (!filled)
            {
                result.Success = false;
                result.Errors.Add($"Failed to fill PDF for {item.ProductCode}");
                result.Message = $"Failed to prepare label for {item.ProductCode}.";
                return false;
            }

            return true;
        }

        private async Task SendDriver(PaperSize paperSize, PrintGroupResult result)
        {
            var driverPath = ResolveDriverPath(paperSize);

            if (string.IsNullOrWhiteSpace(driverPath))
            {
                result.Success = false;
                result.Errors.Add($"Driver file not found for {paperSize} in '{_driversBasePath}'.");
                _logger.LogWarning("Driver file not found for {PaperSize} in {Path}", paperSize, _driversBasePath);
                return;
            }

            var sent = await _printerService.SendDriverAsync(driverPath);

            if (!sent)
            {
                result.Success = false;
                result.Errors.Add($"Failed to send driver for {paperSize}.");
                return;
            }

            await Task.Delay(1500);

            _logger.LogInformation("Driver sent for {PaperSize}: {Driver}", paperSize, driverPath);
        }
		public async Task<PrintGroupResult> StopPrintingAsync(string printJobID)
		{
			var job = await _db.PrintJobs
				.Include(j => j.PrintJobObjects)
				.FirstOrDefaultAsync(j => j.PrintJobID == printJobID);

			if (job == null)
				throw new InvalidOperationException($"Print job '{printJobID}' not found.");

			if (job.Status == Status.Completed)
				throw new InvalidOperationException("Completed job cannot be stopped.");

			if (job.Status == Status.Cancelled)
				throw new InvalidOperationException("Cancelled job cannot be stopped.");

			job.Status = Status.Stopped;

			_db.PrintJobs.Update(job);
			await _db.SaveChangesAsync();

			return new PrintGroupResult
			{
				Success = true,
				Message = "Printing stopped. No more labels should be sent until user continues.",
				JobCompleted = false
			};
		}
		private string ResolveDriverPath(PaperSize paperSize)
        {
            var configuredFileName = _config[$"Drivers:Files:{paperSize}"];

            var candidates = new List<string>();

            if (!string.IsNullOrWhiteSpace(configuredFileName))
                candidates.Add(configuredFileName);

            candidates.Add($"{paperSize}.bak");
            candidates.Add($"{paperSize}.bal");

            if (paperSize == PaperSize.Rrethi)
            {
                candidates.Add("Etiketa Rreth.bak");
                candidates.Add("Etiketa Rrethi.bak");
                candidates.Add("Etiketa Rreth.bal");
                candidates.Add("Etiketa Rrethi.bal");
            }
            else
            {
                candidates.Add($"Etiketa {paperSize}.bak");
                candidates.Add($"Etiketa {paperSize}.bal");
            }

            foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var fullPath = Path.Combine(_driversBasePath, candidate);

                if (File.Exists(fullPath))
                    return fullPath;
            }

            return string.Empty;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Helpers
        // ─────────────────────────────────────────────────────────────────────

        private async Task<PrintJobs> LoadJob(string printJobID)
        {
            var job = await _db.PrintJobs
                .Include(j => j.PrintJobObjects)
                    .ThenInclude(o => o.LabelTemplate)
                .Include(j => j.Client)
                .FirstOrDefaultAsync(j => j.PrintJobID == printJobID);

            if (job == null)
                throw new InvalidOperationException($"Print job '{printJobID}' not found.");

            if (job.Status == Status.Completed || job.Status == Status.Cancelled)
                throw new InvalidOperationException($"Print job is already {job.Status}.");

            return job;
        }

		private async Task<bool> StopWasRequestedAsync(string printJobID)
		{
			return await _db.PrintJobs
				.Where(j => j.PrintJobID == printJobID)
				.Select(j => j.Status == Status.Stopped || j.Status == Status.Cancelled)
				.FirstOrDefaultAsync();
		}

		private bool ClientUsesWhiteText(string clientName)
        {
            var whiteTextClients = _config.GetSection("WhiteTextClients")
                .Get<string[]>() ?? Array.Empty<string>();

            return whiteTextClients.Any(c =>
                c.Equals(clientName, StringComparison.OrdinalIgnoreCase));
        }

        private List<PrintJobObjects> GetPendingItems(PrintJobs job, PaperSize paperSize)
        {
            return job.PrintJobObjects
                .Where(o =>
                    o.Status == Status.Pending &&
                    ResolveItemPaperSize(o) == paperSize)
                .ToList();
        }

		private PaperSize ResolveItemPaperSize(PrintJobObjects item)
		{
			var rrethiProductCode = _config["RrethiPrinting:ProductCode"] ?? "RRETHI";

			if (item.ProductCode.Equals(rrethiProductCode, StringComparison.OrdinalIgnoreCase))
				return PaperSize.Rrethi;

			if (item.LabelTemplate != null)
				return item.LabelTemplate.PaperSize;

			var section = _config.GetSection("ProductSizeMap");

			foreach (var sizeSection in section.GetChildren())
			{
				if (!Enum.TryParse<PaperSize>(sizeSection.Key, ignoreCase: true, out var paperSize))
					continue;

				var codes = sizeSection.Get<string[]>() ?? Array.Empty<string>();

				if (codes.Any(c => c.Equals(item.ProductCode, StringComparison.OrdinalIgnoreCase)))
					return paperSize;
			}

			return PaperSize.Normale;
		}

		private string ResolveTemplatePath(string clientName, PrintJobObjects item)
		{
			var paperSize = ResolveItemPaperSize(item);

			if (item.LabelTemplate != null &&
				!string.IsNullOrWhiteSpace(item.LabelTemplate.PdfPath))
			{
				var templatePath = item.LabelTemplate.PdfPath;

				if (!Path.IsPathRooted(templatePath))
					templatePath = Path.Combine(_labelsBasePath, templatePath);

				if (File.Exists(templatePath))
					return templatePath;
			}

			var clientFolder = GetClientFolderName(clientName);

			List<string> candidates;

			if (paperSize == PaperSize.Rrethi)
			{
				candidates = new List<string>
		{
            // Your real current naming:
            Path.Combine(_labelsBasePath, clientFolder, $"{clientFolder} Rrethi.pdf"),

            // Useful fallback variations:
            Path.Combine(_labelsBasePath, clientFolder, $"{clientFolder.ToUpper()} Rrethi.pdf"),
			Path.Combine(_labelsBasePath, clientFolder, $"{clientFolder.ToLower()} Rrethi.pdf"),
			Path.Combine(_labelsBasePath, clientFolder, $"Rrethi {clientFolder}.pdf"),
		};
			}
			else
			{
				candidates = new List<string>
		{
			Path.Combine(_labelsBasePath, clientFolder, $"{item.ProductCode} {clientFolder} {paperSize}.pdf"),
			Path.Combine(_labelsBasePath, clientFolder, $"{item.ProductCode} {clientFolder.ToUpper()} {paperSize}.pdf"),
			Path.Combine(_labelsBasePath, clientFolder, $"{item.ProductCode} {clientFolder.ToLower()} {paperSize}.pdf")
		};
			}

			foreach (var path in candidates)
			{
				if (File.Exists(path))
					return path;
			}

			_logger.LogWarning(
				"Label file not found for {Code}. Tried: {Paths}",
				item.ProductCode,
				string.Join(" | ", candidates));

			return string.Empty;
		}

		private string GetOutputPath(PrintJobs job, PaperSize paperSize, string itemID)
		{
			var dateFolder = job.CreatedAt.ToString("yyyy-MM-dd");

			var outputDir = Path.Combine(
				_outputBasePath,
				"jobs",
				dateFolder,
				job.PrintJobID,
				paperSize.ToString());

			Directory.CreateDirectory(outputDir);

			return Path.Combine(outputDir, $"{itemID}.pdf");
		}

		public async Task<GeneratedJobPdfResponse> PrepareGeneratedPdfAsync(
	    string printJobID,
	    string printJobObjectID,
	    string? kg = null)
		{
			var job = await _db.PrintJobs
				.Include(j => j.PrintJobObjects)
					.ThenInclude(o => o.LabelTemplate)
				.Include(j => j.Client)
				.FirstOrDefaultAsync(j => j.PrintJobID == printJobID);

			if (job == null)
				throw new InvalidOperationException($"Print job '{printJobID}' not found.");

			var item = job.PrintJobObjects.FirstOrDefault(o =>
				o.PrintJobObjectID == printJobObjectID);

			if (item == null)
				throw new InvalidOperationException($"Print job item '{printJobObjectID}' not found.");

			var paperSize = ResolveItemPaperSize(item);

			var result = new PrintGroupResult
			{
				PaperSize = paperSize
			};

			var prepared = await EnsureFilledPdfAsync(job, paperSize, item, result, kg);

			if (!prepared)
				throw new InvalidOperationException(result.Message ?? "Failed to prepare generated PDF.");

			var outputPath = GetOutputPath(job, paperSize, item.PrintJobObjectID);

			return new GeneratedJobPdfResponse
			{
				PrintJobObjectID = item.PrintJobObjectID,
				ProductCode = item.ProductCode,
				ProductName = ResolveProductName(item),
				PaperSize = paperSize,
				QuantityRequested = item.Quantity_Requested,
				QuantityPrinted = item.Quantity_Printed,
				ExpiryDate = item.Expiry_Date,
				LotNumber = item.Lot_Num ?? string.Empty,
				PdfExists = File.Exists(outputPath),
				PreviewUrl = $"/api/printjobs/{Uri.EscapeDataString(printJobID)}/generated-pdfs/{Uri.EscapeDataString(item.PrintJobObjectID)}/preview"
			};
		}

		public async Task<string> ResolveGeneratedPdfPathAsync(
	string printJobID,
	string printJobObjectID)
		{
			var job = await _db.PrintJobs
				.Include(j => j.PrintJobObjects)
					.ThenInclude(o => o.LabelTemplate)
				.Include(j => j.Client)
				.FirstOrDefaultAsync(j => j.PrintJobID == printJobID);

			if (job == null)
				throw new FileNotFoundException("Print job was not found.");

			var item = job.PrintJobObjects.FirstOrDefault(o =>
				o.PrintJobObjectID == printJobObjectID);

			if (item == null)
				throw new FileNotFoundException("Print job item was not found.");

			var paperSize = ResolveItemPaperSize(item);
			var outputPath = GetOutputPath(job, paperSize, item.PrintJobObjectID);

			var fullOutputPath = Path.GetFullPath(outputPath);
			var fullBasePath = Path.GetFullPath(_outputBasePath);

			if (!fullOutputPath.StartsWith(fullBasePath, StringComparison.OrdinalIgnoreCase))
				throw new InvalidOperationException("Invalid generated PDF path.");

			if (!File.Exists(fullOutputPath))
				throw new FileNotFoundException("Generated PDF file does not exist yet.");

			return fullOutputPath;
		}

		private async Task FinalizeJob(PrintJobs job, PrintGroupResult result)
        {
            var allItems = job.PrintJobObjects.ToList();

            var allDone = allItems.All(o =>
                o.Status == Status.Completed ||
                o.Status == Status.Cancelled);

			if (allDone)
			{
				job.Status = Status.Completed;
				job.CompletedAt = DateTime.UtcNow;
				result.JobCompleted = true;
				result.NextPaperSize = null;
				result.Message = "Print job completed.";

				_logger.LogInformation("PrintJob {JobID} completed", job.PrintJobID);
			}
			else
            {
                var nextPaperSize = allItems
                    .Where(o => o.Status == Status.Pending)
                    .Select(o => (PaperSize?)ResolveItemPaperSize(o))
                    .Distinct()
                    .FirstOrDefault();

                result.NextPaperSize = nextPaperSize;

                if (nextPaperSize.HasValue)
                {
                    result.Message = $"Group done. Next: load {nextPaperSize} paper and click 'Kam ndërruar letrën'.";
                }
            }

            _db.PrintJobs.Update(job);
            await _db.SaveChangesAsync();
        }

        private async Task<PrinterState> GetOrCreatePrinterState()
        {
            var state = await _db.PrinterState.FirstOrDefaultAsync();

            if (state == null)
            {
                state = new PrinterState
                {
                    Id = 1,
                    CurrentPaperSize = null,
                    LastUpdated = null
                };

                _db.PrinterState.Add(state);
                await _db.SaveChangesAsync();
            }

            return state;
        }

		private void CleanupJobOutput(string printJobID)
		{
			try
			{
				// Old legacy path
				var legacyDir = Path.Combine(_outputBasePath, printJobID);

				if (Directory.Exists(legacyDir))
					Directory.Delete(legacyDir, recursive: true);

				// New archive path: labels_output/jobs/yyyy-MM-dd/{printJobID}
				var jobsRoot = Path.Combine(_outputBasePath, "jobs");

				if (Directory.Exists(jobsRoot))
				{
					foreach (var dateDir in Directory.GetDirectories(jobsRoot))
					{
						var jobDir = Path.Combine(dateDir, printJobID);

						if (Directory.Exists(jobDir))
							Directory.Delete(jobDir, recursive: true);
					}
				}
			}
			catch (Exception ex)
			{
				_logger.LogWarning(
					"Failed to clean up output for job {JobID}: {Message}",
					printJobID,
					ex.Message);
			}
		}

		private string GetTestMarkerPath(string printJobID, PaperSize paperSize)
        {
            var outputDir = Path.Combine(_outputBasePath, printJobID, paperSize.ToString());

            Directory.CreateDirectory(outputDir);

            return Path.Combine(outputDir, "_test_printed.marker");
        }

        private bool HasTestPrinted(string printJobID, PaperSize paperSize)
        {
            return File.Exists(GetTestMarkerPath(printJobID, paperSize));
        }

        private void MarkTestPrinted(string printJobID, PaperSize paperSize)
        {
            var markerPath = GetTestMarkerPath(printJobID, paperSize);

            File.WriteAllText(markerPath, DateTime.UtcNow.ToString("O"));
        }

        private void ClearTestPrinted(string printJobID, PaperSize paperSize)
        {
            var markerPath = GetTestMarkerPath(printJobID, paperSize);

            if (File.Exists(markerPath))
                File.Delete(markerPath);
        }

        private string GetClientFolderName(string clientName)
        {
            return System.Globalization.CultureInfo.InvariantCulture.TextInfo
                .ToTitleCase(clientName.ToLower());
        }

        private bool ClientRequiresKg(string clientName)
        {
            var kgClients = _config.GetSection("VariableKgClients")
                .Get<string[]>() ?? Array.Empty<string>();

            return kgClients.Any(c =>
                c.Equals(clientName, StringComparison.OrdinalIgnoreCase));
        }

        private List<string> GetKgOptions()
        {
            return _config.GetSection("KgOptions")
                .Get<string[]>()?
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList()
                ?? new List<string> { "0.5 kg", "1 kg", "2 kg" };
        }

        private string? NormalizeKg(string? kg)
        {
            if (string.IsNullOrWhiteSpace(kg))
                return null;

            return kg.Trim();
        }

        private bool ValidateKgIfRequired(PrintJobs job, string? kg, PrintGroupResult result)
        {
            var clientName = job.Client?.Name ?? string.Empty;

            if (!ClientRequiresKg(clientName))
                return true;

            var normalizedKg = NormalizeKg(kg);

            if (string.IsNullOrWhiteSpace(normalizedKg))
            {
                result.Success = false;
                result.Message = $"Client '{clientName}' requires KG selection.";
                result.Errors.Add("KG value is required for this client.");
                return false;
            }

            var allowed = GetKgOptions();

            if (!allowed.Any(x => x.Equals(normalizedKg, StringComparison.OrdinalIgnoreCase)))
            {
                result.Success = false;
                result.Message = $"Invalid KG value: {normalizedKg}.";
                result.Errors.Add($"Allowed KG values: {string.Join(", ", allowed)}");
                return false;
            }

            return true;
        }

		private string ResolveProductName(PrintJobObjects item)
		{
			var configuredName = _config[$"ProductNames:{item.ProductCode}"];

			if (!string.IsNullOrWhiteSpace(configuredName))
				return configuredName;

			if (!string.IsNullOrWhiteSpace(item.LabelTemplate?.LabelName))
				return item.LabelTemplate.LabelName;

			return item.ProductCode;
		}

		public async Task<bool> DeletePrintJobAsync(string printJobID)
		{
			var job = await _db.PrintJobs
				.Include(j => j.PrintJobObjects)
				.FirstOrDefaultAsync(j => j.PrintJobID == printJobID);

			if (job == null)
				return false;

			var hasPrintedAnything = job.PrintJobObjects.Any(o => o.Quantity_Printed > 0);

			if (hasPrintedAnything)
				throw new InvalidOperationException(
					"This job cannot be deleted because production printing has already started.");

			var deletableStatuses = new[]
			{
		Status.Pending,
		Status.Cancelled,
		Status.Stopped
	};

			if (!deletableStatuses.Contains(job.Status))
				throw new InvalidOperationException(
					$"Only Pending, Cancelled, or Stopped jobs with 0 printed labels can be deleted. Current status: {job.Status}.");

			CleanupJobOutput(printJobID);

			_db.PrintJobObjects.RemoveRange(job.PrintJobObjects);
			_db.PrintJobs.Remove(job);

			await _db.SaveChangesAsync();

			return true;
		}

		public async Task<List<GeneratedJobPdfResponse>> GetGeneratedPdfsAsync(string printJobID)
		{
			var job = await _db.PrintJobs
				.Include(j => j.PrintJobObjects)
					.ThenInclude(o => o.LabelTemplate)
				.Include(j => j.Client)
				.FirstOrDefaultAsync(j => j.PrintJobID == printJobID);

			if (job == null)
				throw new InvalidOperationException($"Print job '{printJobID}' not found.");

			var result = new List<GeneratedJobPdfResponse>();

			foreach (var item in job.PrintJobObjects)
			{
				var paperSize = ResolveItemPaperSize(item);
				var outputPath = GetOutputPath(job, paperSize, item.PrintJobObjectID);
				var exists = File.Exists(outputPath);

				result.Add(new GeneratedJobPdfResponse
				{
					PrintJobObjectID = item.PrintJobObjectID,
					ProductCode = item.ProductCode,
					ProductName = ResolveProductName(item),
					PaperSize = paperSize,
					QuantityRequested = item.Quantity_Requested,
					QuantityPrinted = item.Quantity_Printed,
					ExpiryDate = item.Expiry_Date,
					LotNumber = item.Lot_Num ?? string.Empty,
					PdfExists = exists,
					PreviewUrl = exists
						? $"/api/printjobs/{Uri.EscapeDataString(printJobID)}/generated-pdfs/{Uri.EscapeDataString(item.PrintJobObjectID)}/preview"
						: string.Empty
				});
			}

			return result;
		}

		// ─────────────────────────────────────────────────────────────────────
		// Response builder
		// ─────────────────────────────────────────────────────────────────────

		private async Task<PrintJobResponse> BuildResponseFromDb(PrintJobs job)
        {
            var clientName = job.Client?.Name ?? string.Empty;

            var response = new PrintJobResponse
            {
                PrintJobID = job.PrintJobID,
                ClientID = job.ClientID,
                ClientName = clientName,
                Status = job.Status,
                CreatedAt = job.CreatedAt,
                CompletedAt = job.CompletedAt,
                Notes = job.Notes,
                CreatedBy = job.CreatedBy,
                RequiresKg = ClientRequiresKg(clientName),
                KgOptions = GetKgOptions()
            };

            response.Groups = job.PrintJobObjects
                .GroupBy(o => ResolveItemPaperSize(o))
                .Select(g => new PrintGroupResponse
                {
                    PaperSize = g.Key,
                    IsCompleted = g.All(o => o.Status == Status.Completed),
                    Items = g.Select(o =>
                    {
                        var paperSize = ResolveItemPaperSize(o);
                        var labelPath = ResolveTemplatePath(clientName, o);

                        return new PrintJobItemResponse
                        {
                            PrintJobObjectID = o.PrintJobObjectID,
                            ProductCode = o.ProductCode,
							ProductName = ResolveProductName(o),
							PaperSize = paperSize,
                            QuantityRequested = o.Quantity_Requested,
                            QuantityPrinted = o.Quantity_Printed,
                            ExpiryDate = o.Expiry_Date,
							LotNumber = o.Lot_Num ?? string.Empty,
                            Status = o.Status,
                            LabelFilePath = labelPath,
                            LabelFileFound = !string.IsNullOrWhiteSpace(labelPath) && File.Exists(labelPath)
                        };
                    }).ToList()
                }).ToList();

            return await Task.FromResult(response);
        }
    }
}