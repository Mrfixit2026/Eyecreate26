namespace OTWApp;

partial class Form1
{
    private System.ComponentModel.IContainer components = null;
    private TabControl tabs = null!;
    private DataGridView DriverRoster = null!;
    private Label StatusLabel = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }
        base.Dispose(disposing);
    }

    #region Windows Form Designer generated code

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        Text = "On The Way - School Bus Tracker";
        MinimumSize = new Size(900, 620);
        ClientSize = new Size(1100, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(246, 248, 251);
        Font = new Font("Segoe UI", 10F);

        AutoScaleMode = AutoScaleMode.Font;

        tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Padding = new Point(12, 8)
        };
        tabs.TabPages.Add(CreateParentView());
        tabs.TabPages.Add(CreateDriverView());
        tabs.TabPages.Add(CreateDistrictView());
        Controls.Add(tabs);
    }

    private TabPage CreateParentView()
    {
        var page = new TabPage("Parent")
        {
            BackColor = Color.FromArgb(246, 248, 251),
            Padding = new Padding(24)
        };

        var title = new Label
        {
            Text = "Good morning, Jordan",
            Font = new Font("Segoe UI Semibold", 20F),
            AutoSize = true,
            Location = new Point(24, 22)
        };

        var busCard = CreateCard("BUS 12  /  ROUTE A", 24, 70, 620, 180);
        busCard.Controls.Add(new Label
        {
            Text = "8 min",
            Font = new Font("Segoe UI", 34F, FontStyle.Bold),
            ForeColor = Color.FromArgb(31, 95, 168),
            AutoSize = true,
            Location = new Point(24, 44)
        });
        busCard.Controls.Add(new Label
        {
            Text = "Estimated arrival  •  Oak Street",
            AutoSize = true,
            Location = new Point(24, 98)
        });
        busCard.Controls.Add(new Label
        {
            Text = "ALEX'S STATUS",
            Font = new Font("Segoe UI Semibold", 9F),
            AutoSize = true,
            Location = new Point(360, 32)
        });
        busCard.Controls.Add(new Label
        {
            Text = "Boarding confirmed",
            Font = new Font("Segoe UI Semibold", 13F),
            ForeColor = Color.FromArgb(32, 145, 89),
            AutoSize = true,
            Location = new Point(360, 58)
        });
        busCard.Controls.Add(new Label
        {
            Text = "7:42 AM  •  Oak Street",
            AutoSize = true,
            Location = new Point(360, 88)
        });

        var timeline = CreateCard("TODAY", 664, 70, 380, 180);
        timeline.Controls.Add(new Label
        {
            Text = "07:42  Boarding confirmed\n08:12  Expected school arrival",
            AutoSize = true,
            Location = new Point(24, 48)
        });

        page.Controls.Add(title);
        page.Controls.Add(busCard);
        page.Controls.Add(timeline);
        return page;
    }

    private TabPage CreateDriverView()
    {
        var page = new TabPage("Driver")
        {
            BackColor = Color.FromArgb(246, 248, 251),
            Padding = new Padding(24)
        };

        var title = new Label
        {
            Text = "Route A  /  Bus 12",
            Font = new Font("Segoe UI Semibold", 20F),
            AutoSize = true,
            Location = new Point(24, 22)
        };
        var stop = new Label
        {
            Text = "Oak Street  •  Trip in progress",
            Font = new Font("Segoe UI Semibold", 11F),
            ForeColor = Color.FromArgb(31, 95, 168),
            AutoSize = true,
            Location = new Point(24, 58)
        };

        DriverRoster = new DataGridView
        {
            Location = new Point(24, 100),
            Size = new Size(1020, 430),
            AutoGenerateColumns = false,
            AllowUserToAddRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None
        };
        DriverRoster.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Student",
            HeaderText = "Student",
            DataPropertyName = "Student",
            Width = 240
        });
        DriverRoster.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Stop",
            HeaderText = "Assigned stop",
            DataPropertyName = "Stop",
            Width = 220
        });
        DriverRoster.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Status",
            HeaderText = "Status",
            DataPropertyName = "Status",
            Width = 180
        });
        DriverRoster.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Updated",
            HeaderText = "Updated",
            DataPropertyName = "Updated",
            Width = 150
        });
        DriverRoster.DataSource = new[]
        {
            new RosterRow("Alex Jordan", "Oak Street", "Boarded", "7:42 AM"),
            new RosterRow("Mia Chen", "Pine Avenue", "Awaiting boarding", "-"),
            new RosterRow("Sam Wilson", "Pine Avenue", "Awaiting boarding", "-"),
            new RosterRow("Taylor Brooks", "Maple Drive", "Awaiting boarding", "-")
        };

        var boardButton = CreateActionButton("Record boarding", 24, 548, BoardSelectedStudent);
        var dropOffButton = CreateActionButton("Record drop-off", 230, 548, DropOffSelectedStudent);
        dropOffButton.BackColor = Color.FromArgb(31, 95, 168);

        StatusLabel = new Label
        {
            Text = "Select a student to record an attendance event.",
            AutoSize = true,
            Location = new Point(450, 554)
        };

        page.Controls.Add(title);
        page.Controls.Add(stop);
        page.Controls.Add(DriverRoster);
        page.Controls.Add(boardButton);
        page.Controls.Add(dropOffButton);
        page.Controls.Add(StatusLabel);
        return page;
    }

    private TabPage CreateDistrictView()
    {
        var page = new TabPage("District")
        {
            BackColor = Color.FromArgb(246, 248, 251),
            Padding = new Padding(24)
        };
        var title = new Label
        {
            Text = "District operations",
            Font = new Font("Segoe UI Semibold", 20F),
            AutoSize = true,
            Location = new Point(24, 22)
        };
        page.Controls.Add(title);
        page.Controls.Add(CreateMetricCard("3", "Schools", 24, 80));
        page.Controls.Add(CreateMetricCard("18", "Active buses", 280, 80));
        page.Controls.Add(CreateMetricCard("412", "Students", 536, 80));
        page.Controls.Add(CreateMetricCard("96%", "On-time today", 792, 80));

        var activity = CreateCard("RECENT ACTIVITY", 24, 260, 1048, 330);
        activity.Controls.Add(new Label
        {
            Text =
                "07:42  Bus 12 recorded boarding at Oak Street\n" +
                "07:39  Bus 8 started Route C\n" +
                "07:31  Bus 15 reported a 5-minute delay\n" +
                "07:28  Route B completed its morning trip",
            AutoSize = true,
            Location = new Point(24, 48)
        });
        page.Controls.Add(activity);
        return page;
    }

    private Panel CreateCard(string heading, int x, int y, int width, int height)
    {
        var card = new Panel
        {
            Location = new Point(x, y),
            Size = new Size(width, height),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        card.Controls.Add(new Label
        {
            Text = heading,
            Font = new Font("Segoe UI Semibold", 9F),
            ForeColor = Color.FromArgb(96, 106, 120),
            AutoSize = true,
            Location = new Point(24, 18)
        });
        return card;
    }

    private Panel CreateMetricCard(string value, string label, int x, int y)
    {
        var card = CreateCard(label.ToUpperInvariant(), x, y, 220, 150);
        card.Controls.Add(new Label
        {
            Text = value,
            Font = new Font("Segoe UI", 28F, FontStyle.Bold),
            ForeColor = Color.FromArgb(31, 95, 168),
            AutoSize = true,
            Location = new Point(24, 56)
        });
        return card;
    }

    private Button CreateActionButton(string text, int x, int y, EventHandler handler)
    {
        var button = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(190, 42),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(32, 145, 89),
            ForeColor = Color.White,
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += handler;
        return button;
    }

    #endregion
}

public record RosterRow(string Student, string Stop, string Status, string Updated);
