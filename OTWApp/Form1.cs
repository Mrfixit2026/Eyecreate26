namespace OTWApp;

public partial class Form1 : Form
{
    public Form1()
    {
        InitializeComponent();
    }

    private void BoardSelectedStudent(object? sender, EventArgs e)
    {
        if (DriverRoster.SelectedRows.Count == 0)
        {
            MessageBox.Show("Select a student first.", "On The Way",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var row = DriverRoster.SelectedRows[0];
        row.Cells["Status"].Value = "Boarded";
        row.Cells["Updated"].Value = DateTime.Now.ToString("h:mm tt");
        StatusLabel.Text = $"{row.Cells["Student"].Value} boarded successfully.";
    }

    private void DropOffSelectedStudent(object? sender, EventArgs e)
    {
        if (DriverRoster.SelectedRows.Count == 0)
        {
            MessageBox.Show("Select a student first.", "On The Way",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var row = DriverRoster.SelectedRows[0];
        row.Cells["Status"].Value = "Dropped off";
        row.Cells["Updated"].Value = DateTime.Now.ToString("h:mm tt");
        StatusLabel.Text = $"{row.Cells["Student"].Value} drop-off confirmed.";
    }
}
