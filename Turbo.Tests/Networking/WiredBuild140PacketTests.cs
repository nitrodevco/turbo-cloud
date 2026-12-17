using FluentAssertions;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Networking;

/// <summary>The wired messages of client build 140, byte for byte as its classes read and write them.</summary>
public sealed class WiredBuild140PacketTests
{
    private static readonly WiredUiSnapshot Warning = new()
    {
        FurniId = 30,
        Type = WiredUiType.Warning,
        WindowGroup = "menu",
        Title = "Careful",
        Body = "Really?",
        PrimaryLabel = "Yes",
    };

    /// <summary>A window of each type, with what follows the furni, the type, the group and the title.</summary>
    public static TheoryData<int> WindowTypes => [0, 1, 2, 3, 5];

    private static (WiredUiSnapshot Ui, Action<PayloadWriter> Tail) WindowOf(int type) =>
        type switch
        {
            0 => (Warning with { Type = WiredUiType.Notification }, w =>
                w.String("Really?").String("Yes")
            ),
            1 => (Warning with { SecondaryLabel = "No" }, w =>
                w.String("Really?").String("Yes").Bool(true).String("No")
            ),
            2 => (Warning with { Type = WiredUiType.Confirmation, SecondaryLabel = "No" }, w =>
                w.String("Really?").String("Yes").String("No")
            ),
            3 => (
                Warning with
                {
                    Type = WiredUiType.Keyboard,
                    Body = string.Empty,
                    PrimaryLabel = string.Empty,
                    KeyCodes = [13, 37],
                    BindWasdToArrows = true,
                },
                w => w.Int(2).Int(13).Int(37).Bool(true).Bool(false)
            ),
            _ => (
                Warning with
                {
                    Type = WiredUiType.Cutscene,
                    Body = string.Empty,
                    PrimaryLabel = string.Empty,
                    WindowId = "door",
                    Options = [new WiredUiOptionSnapshot { OptionId = "open", Text = "Open it" }],
                },
                w => w.String("door").Int(1).String("open").String("Open it")
            ),
        };

    [Theory]
    [MemberData(nameof(WindowTypes))]
    public void A_window_is_written_and_read_the_same_way(int type)
    {
        var (ui, tail) = WindowOf(type);
        var payload = PacketHarness.Payload(w =>
        {
            w.Int(30).Short((short)type).String("menu").String("Careful");
            tail(w);
        });

        Sent(new WiredUiShowMessageComposer { Ui = ui }).Should().Equal(payload);
        Read<SaveWiredUiMessage>(nameof(SaveWiredUiMessage) + "Event", payload)
            .Ui.Should()
            .BeEquivalentTo(ui);
    }

    [Fact]
    public void A_warning_without_a_second_button_ends_with_its_flag() =>
        Sent(new WiredUiShowMessageComposer { Ui = Warning })
            .Should()
            .Equal(
                PacketHarness.Payload(w =>
                    w.Int(30)
                        .Short(1)
                        .String("menu")
                        .String("Careful")
                        .String("Really?")
                        .String("Yes")
                        .Bool(false)
                )
            );

    [Fact]
    public void The_answers_to_a_window_have_the_clients_layout()
    {
        Sent(
                new WiredUiInputResultMessageComposer
                {
                    FurniId = 30,
                    RequestId = 4,
                    Input = "primary",
                    Result = WiredUiInputResultType.Accepted,
                    Value = "v",
                }
            )
            .Should()
            .Equal(
                PacketHarness.Payload(w => w.Int(30).Int(4).String("primary").Int(0).String("v"))
            );
        Sent(
                new WiredUiSaveResultMessageComposer
                {
                    FurniId = 30,
                    Error = WiredUiSaveErrorType.None,
                }
            )
            .Should()
            .Equal(PacketHarness.Payload(w => w.Int(30).Int(0)));
    }

    [Fact]
    public void Only_a_speech_operation_carries_a_text() =>
        Sent(
                new WiredCinematicMessageComposer
                {
                    RoomId = 1,
                    Operations =
                    [
                        new WiredCinematicOperationSnapshot
                        {
                            Action = WiredActionType.CINEMATIC_ZOOM_CAMERA,
                            Params = [500, 300],
                            Text = string.Empty,
                        },
                        new WiredCinematicOperationSnapshot
                        {
                            Action = WiredActionType.CINEMATIC_SPEECH,
                            Params = [100],
                            Text = "Hi",
                        },
                    ],
                }
            )
            .Should()
            .Equal(
                PacketHarness.Payload(w =>
                    w.Int(1)
                        .Int(2)
                        .Int(74)
                        .Int(2)
                        .Int(500)
                        .Int(300)
                        .Int(80)
                        .Int(1)
                        .Int(100)
                        .String("Hi")
                )
            );

    [Fact]
    public void Menus_end_the_click_answer_and_have_a_message_for_furni()
    {
        WiredContextMenuOptionSnapshot option = new()
        {
            OptionId = 9,
            Name = "Say hello",
            Enabled = true,
        };

        Sent(
                new WiredClickUserResponseMessageComposer
                {
                    ObjectId = 6,
                    OpenMenu = true,
                    Options = [option],
                }
            )
            .Should()
            .Equal(
                PacketHarness.Payload(w =>
                    w.Int(6).Bool(true).Int(1).Int(9).String("Say hello").Bool(true)
                )
            );
        Sent(new WiredFurniContextMenuMessageComposer { FurniId = 40, Options = [option] })
            .Should()
            .Equal(
                PacketHarness.Payload(w => w.Int(40).Int(1).Int(9).String("Say hello").Bool(true))
            );
        Sent(new WiredPlaySampleMessageComposer { RoomId = 1, SampleId = 20 })
            .Should()
            .Equal(PacketHarness.Payload(w => w.Int(1).Int(20)));
    }

    [Fact]
    public void What_the_client_sends_is_read_as_it_writes_it()
    {
        var input = Read<WiredUiInputMessage>(
            nameof(WiredUiInputMessage) + "Event",
            PacketHarness.Payload(w => w.Int(30).Int(4).String("key_a").String("v"))
        );
        (input.FurniId.Value, input.RequestId, input.Input, input.Value)
            .Should()
            .Be((30, 4, "key_a", "v"));

        var done = Read<WiredCinematicSpeechDoneMessage>(
            nameof(WiredCinematicSpeechDoneMessage) + "Event",
            PacketHarness.Payload(w => w.Int(1).Int(12).Int(2))
        );
        (done.RoomId.Value, done.SpeechId, done.Reason)
            .Should()
            .Be((1, 12, WiredSpeechDoneReasonType.Cancelled));

        var pressed = Read<WiredContextMenuSelectMessage>(
            nameof(WiredContextMenuSelectMessage) + "Event",
            PacketHarness.Payload(w => w.Bool(true).Int(6).Int(9))
        );
        (pressed.IsUser, pressed.ObjectId, pressed.OptionId.Value).Should().Be((true, 6, 9));

        Read<SkipWiredCinematicMessage>(nameof(SkipWiredCinematicMessage) + "Event", [])
            .Should()
            .NotBeNull();
    }

    private static byte[] Sent(IComposer composer)
    {
        var packet = PacketHarness.Encode(composer);

        return packet.PopBytes(packet.Remaining);
    }

    private static T Read<T>(string name, byte[] payload) =>
        PacketHarness.Parse(PacketHarness.Incoming(name), payload).Should().BeOfType<T>().Subject;
}
