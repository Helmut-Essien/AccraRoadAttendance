using AccraRoadAttendance.Models;

using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment;

namespace AccraRoadAttendance.Views.Pages.Reports
{
    public sealed class AbsenteeListReportRow
    {
        public string FullName { get; init; } = string.Empty;
        public string PhoneNumber { get; init; } = "—";
        public string Zone { get; init; } = "—";
        public string Address { get; init; } = "—";
        public string LastAttendance { get; init; } = "Never";
    }

    public class ReportGenerator
    {
        private Document _document = null!;
        private Section _section = null!;
        private readonly Color _blueColor = new Color(3, 119, 162);

        public void GenerateReport(string reportType, object data, DateTime startDate, DateTime endDate, string filePath, string? memberName = null)
        {
            //_document = new Document();
            //_section = _document.AddSection();
            //_section.PageSetup.DifferentFirstPageHeaderFooter = true;
            //_section.PageSetup.TopMargin = "5.3cm";
            //_section.PageSetup.HeaderDistance = "1cm";
            //_section.PageSetup.LeftMargin = "1cm";
            //_section.PageSetup.RightMargin = "1cm";
            ////_section.PageSetup.FooterDistance = "3.2";
            //_section.PageSetup.BottomMargin = "7cm"; // Set bottom margin for footer




            // Add header and footer using the letterhead template from the attached file
            CreateDocument();
            AddLetterhead();
            AddReportContent(reportType, startDate, endDate, data, memberName);
            AddFooter();
            RenderAndSavePdf(filePath);
        }

        private void CreateDocument()
        {
            _document = new Document();
            _section = _document.AddSection();
            _section.PageSetup.DifferentFirstPageHeaderFooter = false;
            _section.PageSetup.TopMargin = "1cm";
            _section.PageSetup.HeaderDistance = "1cm";
            _section.PageSetup.LeftMargin = "1cm";
            _section.PageSetup.RightMargin = "1cm";
            _section.PageSetup.FooterDistance = "0.5cm"; // Increased for space between content and footer line
            _section.PageSetup.BottomMargin = "2.5cm"; // Increased to accommodate footer content and prevent overflow/clipping
        }

        private void AddReportContent(string reportType, DateTime startDate, DateTime endDate, object data, string? memberName)
        {


            // Add report title
            var title = _section.AddParagraph(reportType);
            title.Format.Font.Size = 14;
            title.Format.Font.Bold = true;
            title.Format.Font.Color = Colors.Black;
            title.Format.Alignment = ParagraphAlignment.Center;
            title.Format.SpaceAfter = "0.5cm";

            // Add date range
            if (reportType == "Individual Attendance")
            {
                var dateRange = _section.AddParagraph($"This is the attendance history of {memberName} from {startDate.ToString("dd-MMM-yyyy").ToUpper()} to {endDate.ToString("dd-MMM-yyyy").ToUpper()}");
                dateRange.Format.Font.Size = 12;
                dateRange.Format.Alignment = ParagraphAlignment.Left;
                dateRange.Format.SpaceAfter = "1cm";
            }
            else if (reportType == "Church Attendance Summary")
            {
                var dateRange = _section.AddParagraph($"This is the attendance history of the Church from {startDate.ToString("dd-MMM-yyyy").ToUpper()} to {endDate.ToString("dd-MMM-yyyy").ToUpper()}");
                dateRange.Format.Font.Size = 12;
                dateRange.Format.Alignment = ParagraphAlignment.Left;
                dateRange.Format.SpaceAfter = "1cm";

            }
            else if (reportType == "Service Type Report")
            {
                var service = "";
                foreach (var record in (IEnumerable<dynamic>)data)
                {
                    service = record.ServiceType.ToString();
                }
                var dateRange = _section.AddParagraph($"This is the attendance history of the Church on {service.ToUpper()} from {startDate.ToString("dd-MMM-yyyy").ToUpper()} to {endDate.ToString("dd-MMM-yyyy").ToUpper()}");
                dateRange.Format.Font.Size = 12;
                dateRange.Format.Alignment = ParagraphAlignment.Left;
                dateRange.Format.SpaceAfter = "1cm";

            }



            // Add report-specific table
            switch (reportType)
            {
                case "Individual Attendance":
                    AddIndividualAttendanceTable(data);
                    break;
                case "Church Attendance Summary":
                    AddChurchAttendanceSummaryTable(data);
                    break;
                case "Service Type Report":
                    AddServiceTypeReportTable(data);
                    break;
                case "Demographic Report":
                    AddDemographicReportTable(data);
                    break;
                case "Offering Report":
                    AddOfferingReportTable(data);
                    break;
                case "Visitor and Newcomer Report":
                    AddVisitorReportTable(data);
                    break;
                case "Absentee Report":
                    AddAbsenteeReportTable(data);
                    break;
            }
        }

        //private void AddHeader()
        //{
        //    _document = new Document();
        //    _section = _document.AddSection();
        //    // Enable different first page
        //    _section.PageSetup.DifferentFirstPageHeaderFooter = true;
        //    // Set page margins on the section's PageSetup instead of modifying DefaultPageSetup
        //    _section.PageSetup.TopMargin = "5.3cm";
        //    _section.PageSetup.HeaderDistance = "1cm";
        //    _section.PageSetup.LeftMargin = "1cm";
        //    _section.PageSetup.RightMargin = "1cm";

        //    var header = _section.Headers.Primary;
        //    /*var header = _section.Headers.FirstPage; */// Only first page gets this header

        //    Step 1: Load the image from the application's resources
        //    var imageUri = new Uri("pack://application:,,,/AccraRoadAttendance;component/AppImages/CLogoCropped.png", UriKind.Absolute);
        //    var imageStream = System.Windows.Application.GetResourceStream(imageUri).Stream;

        //    Step 2: Save the image to a temporary file
        //    string tempImagePath = Path.Combine(Path.GetTempPath(), "CLogoc.png");
        //    using (var fileStream = new FileStream(tempImagePath, FileMode.Create))
        //    {
        //        imageStream.CopyTo(fileStream);
        //    }

        //    Logo and Church Name Section
        //   var mainTable = header.AddTable();
        //    mainTable.AddColumn("6.5cm"); // Left column for logo
        //    mainTable.AddColumn("11cm"); // Center column for text
        //    mainTable.AddColumn("1cm"); // Right column (spacer for centering)


        //    var mainRow = mainTable.AddRow();

        //    Instead of adding the image directly, add a paragraph to control alignment
        //   var logoParagraph = mainRow.Cells[0].AddParagraph();
        //    logoParagraph.Format.Alignment = ParagraphAlignment.Right; // Align the paragraph (and image) to the right
        //    var logo = logoParagraph.AddImage(tempImagePath);
        //    logo.Height = "1.5cm"; // Adjust based on your actual text height


        //    Text container
        //    var textCell = mainRow.Cells[1];
        //    textCell.VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment.Center;



        //    Main church name
        //   var churchName = textCell.AddParagraph("Church of Christ");
        //    churchName.Format.Font.Name = "Arial"; // Ensure font supports bold
        //    churchName.Format.Font.Size = 26;
        //    churchName.Format.Font.Bold = true;
        //    churchName.Format.Alignment = ParagraphAlignment.Left; // Align left relative to the cell to position beside the logo

        //    Subtitle with expanded character spacing
        //   var subtitleText = "The Pillar and Foundation of the Truth";
        //    var spacedText = string.Join("\u200A", subtitleText.ToCharArray()); // Using hair space for subtle spacing
        //    var subtitle = textCell.AddParagraph(spacedText);
        //    subtitle.Format.Font.Name = "Arial";
        //    subtitle.Format.Font.Size = 10;
        //    subtitle.Format.Font.Italic = true;
        //    subtitle.Format.Alignment = ParagraphAlignment.Left;
        //    subtitle.Format.SpaceBefore = "0.2cm";


        //    Congregation Name
        //    var congregation = header.AddParagraph("Accra-Road Congregation");
        //    congregation.Format.Font.Size = 16;
        //    congregation.Format.Font.Color = _blueColor;
        //    congregation.Format.Font.Bold = true;
        //    congregation.Format.SpaceBefore = "0.2cm";
        //    congregation.Format.SpaceAfter = "0.2cm";
        //    congregation.Format.Alignment = ParagraphAlignment.Center;

        //    Contact Information Table
        //   var contactTable = header.AddTable();
        //    var T1 = contactTable.AddColumn("9.5cm");
        //    T1.Format.Alignment = ParagraphAlignment.Left;
        //    var T2 = contactTable.AddColumn("9.5cm");
        //    T2.Format.Alignment = ParagraphAlignment.Right;

        //    First row
        //    var row = contactTable.AddRow();
        //    row.Cells[0].AddParagraph("Location: Y0582, SONATA ST");
        //    row.Cells[1].AddParagraph("Amanfro behind JD Restaurant");
        //    row.Format.Alignment = ParagraphAlignment.Center;



        //    Second row
        //    row = contactTable.AddRow();
        //    row.Cells[0].AddParagraph("Email Address: archurchofchrist@gmail.com");
        //    row.Cells[1].AddParagraph("Digital Address: GS-0686-7830");
        //    row.Format.Alignment = ParagraphAlignment.Center;

        //    Third row
        //    row = contactTable.AddRow();
        //    var telCell = row.Cells[0].AddParagraph("TEL: 0244265642/0244161872");
        //    row.Cells[1].AddParagraph("P.O.Box WU 554, Kasoa.");
        //    Add horizontal line
        //   var classificationBar = _section.Headers.FirstPage.AddParagraph();
        //    classificationBar.Format.Borders.Top.Width = 3;
        //    classificationBar.Format.Borders.Top.Color = Colors.Black;
        //    classificationBar.Format.SpaceBefore = "0.2cm";
        //    classificationBar.Format.SpaceAfter = "0.1cm";

        //    AddHeaderContent(_section.Headers.FirstPage);
        //}

        private void AddLetterhead()
        {// Step 1: Load the image from the application's resources
            var imageUri = new Uri("pack://application:,,,/AccraRoadAttendance;component/AppImages/CLogoCropped.png", UriKind.Absolute);
            var imageStream = System.Windows.Application.GetResourceStream(imageUri).Stream;

            // Step 2: Save the image to a temporary file
            string tempImagePath = Path.Combine(Path.GetTempPath(), "CLogoc.png");
            using (var fileStream = new FileStream(tempImagePath, FileMode.Create))
            {
                imageStream.CopyTo(fileStream);
            }

            // Logo and Church Name Section
            var mainTable = _section.AddTable();
            mainTable.AddColumn("6.5cm"); // Left column for logo
            mainTable.AddColumn("11cm"); // Center column for text
            mainTable.AddColumn("1cm"); // Right column (spacer for centering)


            var mainRow = mainTable.AddRow();

            // Instead of adding the image directly, add a paragraph to control alignment
            var logoParagraph = mainRow.Cells[0].AddParagraph();
            logoParagraph.Format.Alignment = ParagraphAlignment.Right; // Align the paragraph (and image) to the right
            var logo = logoParagraph.AddImage(tempImagePath);
            logo.Height = "1.5cm"; // Adjust based on your actual text height


            // Text container
            var textCell = mainRow.Cells[1];
            textCell.VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment.Center;



            // Main church name
            var churchName = textCell.AddParagraph("Church of Christ");
            churchName.Format.Font.Name = "Arial"; // Ensure font supports bold
            churchName.Format.Font.Size = 26;
            churchName.Format.Font.Bold = true;
            churchName.Format.Alignment = ParagraphAlignment.Left; // Align left relative to the cell to position beside the logo

            // Subtitle with expanded character spacing
            var subtitleText = "The Pillar and Foundation of the Truth";
            var spacedText = string.Join("\u200A", subtitleText.ToCharArray()); // Using hair space for subtle spacing
            var subtitle = textCell.AddParagraph(spacedText);
            subtitle.Format.Font.Name = "Arial";
            subtitle.Format.Font.Size = 10;
            subtitle.Format.Font.Italic = true;
            subtitle.Format.Alignment = ParagraphAlignment.Left;
            //subtitle.Format.SpaceBefore = "0.2cm";



            // Congregation Name
            var congregation = _section.AddParagraph("Accra-Road Congregation");
            congregation.Format.Font.Size = 16;
            congregation.Format.Font.Color = _blueColor;
            congregation.Format.Font.Bold = true;
            congregation.Format.SpaceBefore = "0.2cm";
            congregation.Format.SpaceAfter = "0.2cm";
            congregation.Format.Alignment = ParagraphAlignment.Center;

            // Contact Information Table
            var contactTable = _section.AddTable();
            var T1 = contactTable.AddColumn("9.5cm");
            T1.Format.Alignment = ParagraphAlignment.Left;
            var T2 = contactTable.AddColumn("9.5cm");
            T2.Format.Alignment = ParagraphAlignment.Right;

            // First row
            var row = contactTable.AddRow();
            row.Cells[0].AddParagraph("Location: Y0582, SONATA ST");
            row.Cells[1].AddParagraph("Amanfro behind JD Restaurant");
            //row.Format.Alignment = ParagraphAlignment.Center;



            // Second row
            row = contactTable.AddRow();
            row.Cells[0].AddParagraph("Email Address: archurchofchrist@gmail.com");
            row.Cells[1].AddParagraph("Digital Address: GS-0686-7830");
            //row.Format.Alignment = ParagraphAlignment.Center;

            // Third row
            row = contactTable.AddRow();
            var telCell = row.Cells[0].AddParagraph("TEL: 0244265642/0244161872");
            row.Cells[1].AddParagraph("P.O.Box WU 554, Kasoa.");
            // Add horizontal line
            var classificationBar = _section.AddParagraph();
            classificationBar.Format.Borders.Top.Width = 3;
            classificationBar.Format.Borders.Top.Color = Colors.Black;
            classificationBar.Format.SpaceBefore = "0.2cm";
            classificationBar.Format.SpaceAfter = "0.1cm";
        }

        private void AddFooter()
        {
            //var footer = _section.Footers.Primary;
            // Add to first page footer
            AddFooterContent(_section.Footers.FirstPage);

            // Add to primary footer (all other pages)
            AddFooterContent(_section.Footers.Primary);



        }

        private void AddFooterContent(HeaderFooter footer)
        {
            // Horizontal line
            var line = footer.AddParagraph();
            line.Format.Borders.Top.Width = 0.75;
            line.Format.Borders.Top.Color = Colors.Black;
            line.Format.SpaceBefore = "0.2cm";
        

            var footTable = footer.AddTable();
            footTable.AddColumn("14cm").Format.Alignment = ParagraphAlignment.Left; // Left column for Bible verse
            footTable.AddColumn("5cm").Format.Alignment = ParagraphAlignment.Right; // Right column for pageNumber

            var footRow = footTable.AddRow();


            var bibleVerse = footRow.Cells[0].AddParagraph();
            bibleVerse.AddText("“Salute one another with holy kiss, the Churches of Christ salute you” Romans 16:16");
            bibleVerse.Format.Font.Name = "Arial";
            bibleVerse.Format.Font.Size = 10;
            bibleVerse.Format.Font.Italic = true;
            bibleVerse.Format.Alignment = ParagraphAlignment.Left;

            // Text container
            var pageCell = footRow.Cells[1].AddParagraph();
            pageCell.AddText("Page ");
            pageCell.AddPageField();
            pageCell.AddText(" of ");
            pageCell.AddNumPagesField();
            pageCell.Format.Alignment = ParagraphAlignment.Right;
        }

        private void RenderAndSavePdf(string filePath)
        {
            var renderer = new PdfDocumentRenderer();
            renderer.Document = _document;
            renderer.RenderDocument();
            renderer.PdfDocument.Save(filePath);
        }

        private void AddIndividualAttendanceTable(object data)
        {
            



            // Create dossier-style table
            var table = _section.AddTable();
            table.Style = "Table";
            //table.Borders.Color = Colors.Black;
            //table.Borders.Width = 0.75;

            // Columns: Date | Operation Codename | Status | Authentication
            table.AddColumn("3.5cm").Format.Alignment = ParagraphAlignment.Center;
            table.AddColumn("4.5cm").Format.Alignment = ParagraphAlignment.Left;
            table.AddColumn("3cm").Format.Alignment = ParagraphAlignment.Center;
            table.AddColumn("4cm").Format.Alignment = ParagraphAlignment.Left;

            // Create header row with black background
            var headerRow = table.AddRow();
            headerRow.HeadingFormat = true;
            headerRow.Format.Font.Bold = true;
            headerRow.Format.Font.Color = Colors.White;
            headerRow.Format.Font.Size = 15;
            headerRow.Format.Shading.Color = Colors.Black;
            headerRow.VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment.Center;
            headerRow.Format.Alignment = ParagraphAlignment.Center;
            headerRow.Height = "1cm";

            headerRow.Cells[0].AddParagraph("Service Date");
            headerRow.Cells[1].AddParagraph("Service Type");
            headerRow.Cells[2].AddParagraph("Status");
            headerRow.Cells[3].AddParagraph("Notes");

            foreach (var record in (IEnumerable<dynamic>)data)
            {
                var row = table.AddRow();
                row.VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment.Center;
                row.Format.Font.Name = "Courier New";
                row.Format.Font.Size = 10;

                // Convert dates to classified format
                var dateCell = row.Cells[0];
                dateCell.AddParagraph(record.ServiceDate.ToString("dd-MMM-yyyy").ToUpper());

                row.Cells[1].AddParagraph(record.ServiceType.ToString());
                row.Cells[2].AddParagraph(record.Status.ToString());
                row.Cells[3].AddParagraph(record.Notes?.ToString() ?? "");

                // Key Change: Allow rows to expand vertically
                row.HeightRule = RowHeightRule.Auto;
            }

        }

        private void AddChurchAttendanceSummaryTable(object data)
        {
            var table = _section.AddTable();
            table.Style = "Table";

            //table.Borders.Width = 0.5;
            table.AddColumn("2cm").Format.Alignment = ParagraphAlignment.Left; // Summary Date
            table.AddColumn("4cm").Format.Alignment = ParagraphAlignment.Center; // Service Type
            table.AddColumn("2cm").Format.Alignment = ParagraphAlignment.Center; ; // Total Present
            table.AddColumn("2cm").Format.Alignment = ParagraphAlignment.Center; ; // Male Present
            table.AddColumn("2cm").Format.Alignment = ParagraphAlignment.Center; ; // Female Present
            table.AddColumn("2cm").Format.Alignment = ParagraphAlignment.Center; ; // Visitors
            table.AddColumn("2cm").Format.Alignment = ParagraphAlignment.Center; ; // Children
            table.AddColumn("3cm").Format.Alignment = ParagraphAlignment.Right; ; // Offering

            var headerRow = table.AddRow();
            headerRow.HeadingFormat = true;
            headerRow.Format.Font.Bold = true;
            headerRow.Format.Font.Color = Colors.White;
            headerRow.Format.Shading.Color = Colors.Black;
            headerRow.VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment.Center;
            headerRow.Format.Alignment = ParagraphAlignment.Center;
            headerRow.Height = "1cm";

            headerRow.Cells[0].AddParagraph("Date");
            headerRow.Cells[1].AddParagraph("Service");
            headerRow.Cells[2].AddParagraph("Total");
            headerRow.Cells[3].AddParagraph("Males");
            headerRow.Cells[4].AddParagraph("Females");
            headerRow.Cells[5].AddParagraph("Visitors");
            headerRow.Cells[6].AddParagraph("Children");
            headerRow.Cells[7].AddParagraph("Offering");

            foreach (var record in (IEnumerable<dynamic>)data)
            {
                var row = table.AddRow();
                row.VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment.Center;
                row.Format.Font.Name = "Courier New";
                row.Format.Font.Size = 10;
                row.Height = "0.6cm";

                row.Cells[0].AddParagraph(record.SummaryDate.ToShortDateString());
                row.Cells[1].AddParagraph(record.ServiceType.ToString());
                row.Cells[2].AddParagraph(record.TotalPresent.ToString());
                row.Cells[3].AddParagraph(record.TotalMalePresent.ToString());
                row.Cells[4].AddParagraph(record.TotalFemalePresent.ToString());
                row.Cells[5].AddParagraph(record.Visitors.ToString());
                row.Cells[6].AddParagraph(record.Children.ToString());
                //row.Cells[7].AddParagraph(record.OfferingAmount.ToString("C"));
                // Format as Ghana Cedis (GH₵)
                row.Cells[7].AddParagraph($"₵{record.OfferingAmount: #,##0.00}");

                // Enable automatic row height for wrapped text
                //row.HeightRule = RowHeightRule.Auto;

            }
        }

        private void AddServiceTypeReportTable(object data)
        {
            var table = _section.AddTable();
            //table.Borders.Width = 0.5;
            table.AddColumn("2cm").Format.Alignment = ParagraphAlignment.Left; // Summary Date
            table.AddColumn("3.6cm").Format.Alignment = ParagraphAlignment.Center; // Service Type
            table.AddColumn("1.6cm").Format.Alignment = ParagraphAlignment.Center; // Males
            table.AddColumn("1.8cm").Format.Alignment = ParagraphAlignment.Center; // Females
            table.AddColumn("2.2cm").Format.Alignment = ParagraphAlignment.Center; // Members Present
            table.AddColumn("1.8cm").Format.Alignment = ParagraphAlignment.Center; // Children
            table.AddColumn("1.8cm").Format.Alignment = ParagraphAlignment.Center; // Visitors
            table.AddColumn("2.6cm").Format.Alignment = ParagraphAlignment.Center; // Total Attendance

            var headerRow = table.AddRow();
            headerRow.HeadingFormat = true;
            headerRow.Format.Font.Bold = true;
            headerRow.Format.Font.Color = Colors.White;
            headerRow.Format.Shading.Color = Colors.Black;
            headerRow.VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment.Center;
            headerRow.Format.Alignment = ParagraphAlignment.Center;
            headerRow.Height = "1cm";

            headerRow.Cells[0].AddParagraph("Date");
            headerRow.Cells[1].AddParagraph("Service");
            headerRow.Cells[2].AddParagraph("Males");
            headerRow.Cells[3].AddParagraph("Females");
            headerRow.Cells[4].AddParagraph("Members Present");
            headerRow.Cells[5].AddParagraph("Children");
            headerRow.Cells[6].AddParagraph("Visitors");
            headerRow.Cells[7].AddParagraph("Total Attendance");

            foreach (var record in (IEnumerable<dynamic>)data)
            {
                var row = table.AddRow();
                row.VerticalAlignment = MigraDoc.DocumentObjectModel.Tables.VerticalAlignment.Center;
                row.Format.Font.Name = "Courier New";
                row.Format.Font.Size = 9;
                row.Height = "0.6cm";

                row.Cells[0].AddParagraph(record.SummaryDate.ToShortDateString());
                row.Cells[1].AddParagraph(record.ServiceType.ToString());
                row.Cells[2].AddParagraph(record.MalePresent.ToString());
                row.Cells[3].AddParagraph(record.FemalePresent.ToString());
                row.Cells[4].AddParagraph(record.MembersPresent.ToString());
                row.Cells[5].AddParagraph(record.Children.ToString());
                row.Cells[6].AddParagraph(record.Visitors.ToString());
                row.Cells[7].AddParagraph(record.TotalAttendance.ToString());
            }
        }

        private void AddDemographicReportTable(object data)
        {
            var table = _section.AddTable();
            table.Borders.Width = 0.5;
            table.AddColumn("5cm"); // Gender
            table.AddColumn("5cm"); // Total Present

            var headerRow = table.AddRow();
            headerRow.HeadingFormat = true;
            headerRow.Format.Font.Bold = true;
            headerRow.Cells[0].AddParagraph("Gender");
            headerRow.Cells[1].AddParagraph("Unique members");

            foreach (var record in (IEnumerable<dynamic>)data)
            {
                var row = table.AddRow();
                row.Cells[0].AddParagraph(record.Gender.ToString());
                row.Cells[1].AddParagraph(record.UniqueMembers.ToString());
            }
        }

        private void AddOfferingReportTable(object data)
        {
            var table = _section.AddTable();
            table.Borders.Width = 0.5;
            table.AddColumn("5cm"); // Summary Date
            table.AddColumn("5cm"); // Service Type
            table.AddColumn("4cm"); // Offering Amount

            var headerRow = table.AddRow();
            headerRow.HeadingFormat = true;
            headerRow.Format.Font.Bold = true;
            headerRow.Cells[0].AddParagraph("Date");
            headerRow.Cells[1].AddParagraph("Service");
            headerRow.Cells[2].AddParagraph("Offering");

            foreach (var record in (IEnumerable<dynamic>)data)
            {
                var row = table.AddRow();
                row.Cells[0].AddParagraph(record.Date?.ToString() ?? string.Empty);
                row.Cells[1].AddParagraph(record.Service.ToString());
                row.Cells[2].AddParagraph(record.OfferingAmount.ToString("C"));
            }
        }

        private void AddVisitorReportTable(object data)
        {
            var table = _section.AddTable();
            table.Borders.Width = 0.5;
            table.AddColumn("3cm");
            table.AddColumn("3.5cm");
            table.AddColumn("6cm");
            table.AddColumn("4cm");

            var headerRow = table.AddRow();
            headerRow.HeadingFormat = true;
            headerRow.Format.Font.Bold = true;
            headerRow.Cells[0].AddParagraph("Type");
            headerRow.Cells[1].AddParagraph("Date");
            headerRow.Cells[2].AddParagraph("Name / Service");
            headerRow.Cells[3].AddParagraph("Visitors / Phone");

            foreach (var record in (IEnumerable<dynamic>)data)
            {
                var row = table.AddRow();
                row.Cells[0].AddParagraph(record.RecordType.ToString());
                row.Cells[1].AddParagraph(record.Date.ToString());
                row.Cells[2].AddParagraph(record.NameOrService.ToString());
                row.Cells[3].AddParagraph(record.Detail.ToString());
            }
        }

        private void AddAbsenteeReportTable(object data)
        {
            var table = _section.AddTable();
            table.Borders.Width = 0.5;
            table.AddColumn("5.5cm"); // Full Name
            table.AddColumn("2cm"); // Present
            table.AddColumn("2cm"); // Excused
            table.AddColumn("3cm"); // Eligible Services
            table.AddColumn("3cm"); // Attendance %

            var headerRow = table.AddRow();
            headerRow.HeadingFormat = true;
            headerRow.Format.Font.Bold = true;
            headerRow.Cells[0].AddParagraph("Full Name");
            headerRow.Cells[1].AddParagraph("Present");
            headerRow.Cells[2].AddParagraph("Excused");
            headerRow.Cells[3].AddParagraph("Eligible Services");
            headerRow.Cells[4].AddParagraph("Attendance %");

            foreach (var record in (IEnumerable<dynamic>)data)
            {
                var row = table.AddRow();
                row.Cells[0].AddParagraph(record.FullName.ToString());
                row.Cells[1].AddParagraph(record.Present.ToString());
                row.Cells[2].AddParagraph(record.Excused.ToString());
                row.Cells[3].AddParagraph(record.EligibleServices.ToString());
                row.Cells[4].AddParagraph($"{record.AttendancePercentage:F1}%");
            }
        }




        /// <summary>
        /// Exports the Dashboard's "Absent 14+ Days" list with the standard church letterhead.
        /// </summary>
        public void GenerateAbsentFourteenDaysReport(
            IReadOnlyList<AbsenteeListReportRow> rows,
            DateTime generatedAt,
            string filePath)
        {
            CreateDocument();
            AddLetterhead();

            var title = _section.AddParagraph("Absent 14+ Days");
            title.Format.Font.Name = "Arial";
            title.Format.Font.Size = 14;
            title.Format.Font.Bold = true;
            title.Format.Alignment = ParagraphAlignment.Center;
            title.Format.SpaceAfter = "0.2cm";

            var countLabel = rows.Count == 1 ? "1 member" : $"{rows.Count} members";
            var subtitle = _section.AddParagraph(
                $"Active members with no present attendance in the last 14 days. " +
                $"Generated {generatedAt:dd MMM yyyy HH:mm}. Total: {countLabel}.");
            subtitle.Format.Font.Name = "Arial";
            subtitle.Format.Font.Size = 10;
            subtitle.Format.Alignment = ParagraphAlignment.Center;
            subtitle.Format.SpaceAfter = "0.6cm";

            AddAbsentFourteenDaysTable(rows);
            AddFooter();
            RenderAndSavePdf(filePath);
        }

        private void AddAbsentFourteenDaysTable(IReadOnlyList<AbsenteeListReportRow> rows)
        {
            if (rows.Count == 0)
            {
                var empty = _section.AddParagraph("No active members match this list.");
                empty.Format.Font.Name = "Arial";
                empty.Format.Font.Size = 10;
                empty.Format.Font.Italic = true;
                empty.Format.Alignment = ParagraphAlignment.Center;
                return;
            }

            var table = _section.AddTable();
            table.Borders.Width = 0.5;
            table.AddColumn("4.2cm").Format.Alignment = ParagraphAlignment.Left;
            table.AddColumn("2.9cm").Format.Alignment = ParagraphAlignment.Left;
            table.AddColumn("2.7cm").Format.Alignment = ParagraphAlignment.Left;
            table.AddColumn("5.4cm").Format.Alignment = ParagraphAlignment.Left;
            table.AddColumn("3.8cm").Format.Alignment = ParagraphAlignment.Left;

            var headerRow = table.AddRow();
            headerRow.HeadingFormat = true;
            headerRow.Format.Font.Name = "Arial";
            headerRow.Format.Font.Size = 10;
            headerRow.Format.Font.Bold = true;
            headerRow.Cells[0].AddParagraph("Full Name");
            headerRow.Cells[1].AddParagraph("Phone Number");
            headerRow.Cells[2].AddParagraph("Zone");
            headerRow.Cells[3].AddParagraph("Address");
            headerRow.Cells[4].AddParagraph("Last Attendance");

            foreach (var item in rows)
            {
                var row = table.AddRow();
                row.Format.Font.Name = "Arial";
                row.Format.Font.Size = 10;
                row.Cells[0].AddParagraph(item.FullName);
                row.Cells[1].AddParagraph(item.PhoneNumber);
                row.Cells[2].AddParagraph(item.Zone);
                row.Cells[3].AddParagraph(item.Address);
                row.Cells[4].AddParagraph(item.LastAttendance);
            }
        }

        //Method to print member profile details
        public void GenerateMemberDetailsReport(Member member, string filePath)
        {
            CreateDocument();
            AddLetterhead();
            //_section.PageSetup.TopMargin = "5.7cm"; // Override for this report if needed
            //AddHeaderContent(_section.Headers.FirstPage);

            //AddHeader();
            AddMemberDetailsContent(member);
            AddFooter();
            RenderAndSavePdf(filePath);
        }



        private void AddMemberDetailsContent(Member member)
        {
            // Add member name
            var nameParagraph = _section.AddParagraph(member.FullName.ToUpper());
            nameParagraph.Format.Font.Name = "Arial";
            nameParagraph.Format.Font.Size = 18;
            nameParagraph.Format.Font.Bold = true;
            nameParagraph.Format.Alignment = ParagraphAlignment.Center;
            nameParagraph.Format.SpaceAfter = "0.5cm";

            // Add photo
            if (!string.IsNullOrEmpty(member.PicturePath) && File.Exists(member.PicturePath))
            {
                try
                {
                    var image = _section.AddImage(member.PicturePath);
                    image.Height = "4cm";
                    image.Width = "4cm";
                    image.LockAspectRatio = true;
                    image.RelativeHorizontal = RelativeHorizontal.Page;
                    image.Left = ShapePosition.Center;
                    image.Top = "0.5cm";
                    //image.Format.SpaceAfter = "0.5cm";
                }
                catch
                {
                    var noPhoto = _section.AddParagraph("No Photo Available");
                    noPhoto.Format.Font.Name = "Arial";
                    noPhoto.Format.Font.Size = 10;
                    noPhoto.Format.Alignment = ParagraphAlignment.Center;
                    noPhoto.Format.SpaceAfter = "0.5cm";
                }
            }
            else
            {
                var noPhoto = _section.AddParagraph("No Photo Available");
                noPhoto.Format.Font.Name = "Arial";
                noPhoto.Format.Font.Size = 10;
                noPhoto.Format.Alignment = ParagraphAlignment.Center;
                noPhoto.Format.SpaceAfter = "0.5cm";
            }

            // Add summary line
            var summary = _section.AddParagraph();
            summary.AddText($"Member since {member.MembershipStartDate:dd-MMM-yyyy}, {(member.IsActive ? "Active" : "Inactive")}");
            if (member.IsBaptized)
                summary.AddText($", Baptized on {member.BaptismDate?.ToString("dd-MMM-yyyy") ?? "N/A"}");
            else
                summary.AddText(", Not Baptized");
            summary.Format.Font.Name = "Arial";
            summary.Format.Font.Size = 10;
            summary.Format.Font.Italic = true;
            summary.Format.Alignment = ParagraphAlignment.Center;
            summary.Format.SpaceAfter = "1cm";

            // Add sections with bullet points and lines
            AddCardSection("PERSONAL INFO", new Dictionary<string, string>
    {
        {"Full Name", member.FullName},
        {"Gender", member.Sex.ToString()},
        {"Date of Birth", member.DateOfBirth?.ToString("dd-MMM-yyyy") ?? "N/A"},
        {"Nationality", member.Nationality ?? "N/A"}
    });

            //AddHorizontalLine();

            AddCardSection("CONTACT INFO", new Dictionary<string, string>
    {
        {"Phone Number", member.PhoneNumber ?? "N/A"},
        {"Email Address", member.Email ?? "N/A"},
        {"Physical Address", member.Address ?? "N/A"}
    });

            //AddHorizontalLine();

            AddCardSection("MEMBERSHIP INFO", new Dictionary<string, string>
    {
        {"Membership Status", member.IsActive ? "Active" : "Inactive"},
        {"Member Since", member.MembershipStartDate.ToString("dd-MMM-yyyy")},
        {"Baptism Status", member.IsBaptized ? "Baptized" : "Not Baptized"},
        {"Baptism Date", member.IsBaptized ? (member.BaptismDate?.ToString("dd-MMM-yyyy") ?? "N/A") : "N/A"}
    });

            //AddHorizontalLine();

            AddCardSection("FAMILY INFO", new Dictionary<string, string>
    {
        {"Marital Status", member.maritalStatus.ToString()},
        {"Family Member in Church", member.HasFamilyMemberInChurch ? "Yes" : "No"},
        {"Family Member Name", member.HasFamilyMemberInChurch ? (member.FamilyMemberName ?? "N/A") : "N/A"},
        {"Family Member Contact", member.HasFamilyMemberInChurch ? (member.FamilyMemberContact ?? "N/A") : "N/A"}
    });

            //AddHorizontalLine();

            AddCardSection("OTHER INFO", new Dictionary<string, string>
    {
        {"Occupation", member.occupationType?.ToString() ?? "N/A"},
        {"Education Level", member.educationalLevel?.ToString() ?? "N/A"},
        {"Skills", member.Skills ?? "N/A"},
        {"Hometown", member.Hometown ?? "N/A"}
    });

            //AddHorizontalLine();

            AddCardSection("EMERGENCY CONTACT", new Dictionary<string, string>
    {
        {"Next of Kin Name", member.NextOfKinName ?? "N/A"},
        {"Next of Kin Contact", member.NextOfKinContact ?? "N/A"}
    });
        }

        private void AddFormalSection(string sectionTitle, Dictionary<string, string> details)
        {
            // Section header
            var sectionHeader = _section.AddParagraph(sectionTitle.ToUpper());
            sectionHeader.Format.Font.Name = "Arial";
            sectionHeader.Format.Font.Size = 12;
            sectionHeader.Format.Font.Bold = true;
            sectionHeader.Format.Font.Color = Colors.Blue; // Professional blue for headings
            sectionHeader.Format.SpaceBefore = Unit.FromCentimeter(0.8);
            sectionHeader.Format.SpaceAfter = Unit.FromCentimeter(0.3);

            // Details table
            var detailTable = _section.AddTable();
            detailTable.Borders.Width = 0.5;
            detailTable.AddColumn(Unit.FromCentimeter(4)); // Label column
            detailTable.AddColumn(Unit.FromCentimeter(12)); // Value column

            foreach (var detail in details)
            {
                var row = detailTable.AddRow();
                row.Format.Font.Name = "Arial";
                row.Format.Font.Size = 10;

                var keyParagraph = row.Cells[0].AddParagraph(detail.Key + ":");
                keyParagraph.Format.Font.Bold = true;

                row.Cells[1].AddParagraph(detail.Value ?? "N/A");
            }
        }

        private bool _isFirstCard = true; // Add this field to your class to track the first card

        private void AddCardSection(string title, Dictionary<string, string> details)
        {
            // Add horizontal line for non-first cards
            if (!_isFirstCard)
            {
                var line = _section.AddParagraph();
                line.Format.Borders.Top.Width = "0.5pt"; // Line above the card
                line.Format.Borders.Top.Color = Colors.Black;
                line.Format.SpaceBefore = "0.5cm";
                line.Format.SpaceAfter = "0.5cm";
            }
            // Add section title
            var titleParagraph = _section.AddParagraph(title);
            titleParagraph.Format.Font.Name = "Arial";
            titleParagraph.Format.Font.Size = 12;
            titleParagraph.Format.Font.Bold = true;
            titleParagraph.Format.Font.Color = _blueColor; // Matches header/footer
            titleParagraph.Format.SpaceBefore = "0.5cm";
            titleParagraph.Format.SpaceAfter = "0.3cm";

            // Chain the title to the first detail (if any details exist)
            if (details.Any())
            {
                titleParagraph.Format.KeepWithNext = true;
            }

            // Add bullet-pointed details, chaining all except the last
            int count = details.Count;
            int index = 0;

            // Add bullet-pointed details
            foreach (var detail in details)
            {
                var p = _section.AddParagraph();
                p.AddText("• "); // Bullet point
                p.AddFormattedText($"{detail.Key}: ", TextFormat.Bold);
                p.AddText(detail.Value ?? "N/A");
                p.Format.Font.Name = "Arial";
                p.Format.Font.Size = 10;
                p.Format.SpaceAfter = "0.2cm";

                // Keep with next detail if not the last one
                if (index < count - 1)
                {
                    p.Format.KeepWithNext = true;
                }
                index++;
            }
            // After the first card is added, set flag to false
            _isFirstCard = false;
        }

        public void GenerateLetterheadOnly(string filePath)
        {
            CreateDocument();
            AddLetterhead();
            AddLetterheadFooter(); // Footer without page numbers
            RenderAndSavePdf(filePath);
        }

        private void AddLetterheadFooter()
        {
            // Add to first page footer
            AddLetterheadFooterContent(_section.Footers.FirstPage);

            // Add to primary footer (all other pages)
            AddLetterheadFooterContent(_section.Footers.Primary);
        }

        private void AddLetterheadFooterContent(HeaderFooter footer)
        {
            // Horizontal line
            var line = footer.AddParagraph();
            line.Format.Borders.Top.Width = 0.75;
            line.Format.Borders.Top.Color = Colors.Black;
            line.Format.SpaceBefore = "0.2cm";

            // Only the Bible verse, no page numbers
            var bibleVerse = footer.AddParagraph();
            bibleVerse.AddText("“Salute one another with holy kiss, the Churches of Christ salute you” Romans 16:16");
            bibleVerse.Format.Font.Name = "Arial";
            bibleVerse.Format.Font.Size = 10;
            bibleVerse.Format.Font.Italic = true;
            bibleVerse.Format.Alignment = ParagraphAlignment.Left;
        }
    }
}
        
    
