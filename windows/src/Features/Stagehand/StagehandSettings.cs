namespace Duet
{
    sealed class StagehandSettings : Page
    {
        static readonly string Layout = ViewFrame.SwitchRow("StagehandSwitch", "Stagehand", "Its lights and screens shortcuts on your phone and in Ctrl+K.",
            below: "<TextBlock x:Name='StagehandState' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>");

        readonly StagehandFeature stagehand;

        public StagehandSettings(PhoneLink link, StagehandFeature stagehand) : base(link, new Feature[] { stagehand }, Layout)
        {
            this.stagehand = stagehand;
            Toggle("StagehandSwitch", stagehand.Enabled, stagehand.SetEnabled);
        }

        public override void Render()
        {
            Show("StagehandState", stagehand.Enabled);
            Text("StagehandState", stagehand.Running ? "Stagehand is running" : StagehandFeature.Installed ? "Open Stagehand to use them" : "Needs Stagehand on this PC");
        }
    }
}
