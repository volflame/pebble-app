// iOS's own time wheel for pebble's daily nudge and quiet hours (PebbleNativeTime.cs): a UIDatePicker with wheels in a
// short sheet from the bottom of the screen, titled with the time being set, with a "done" button. The wheels tick with
// a haptic click as each value passes, like the Clock app. The time goes back to Unity each time the wheels settle, and
// once more when the sheet closes ("done", or swiped down).

#import <UIKit/UIKit.h>

extern "C" UIViewController* UnityGetGLViewController();

typedef void (*PebbleTimeChanged)(int hour, int minute);
typedef void (*PebbleTimeClosed)(void);

@interface PebbleTimeSheet : UIViewController <UISheetPresentationControllerDelegate>
@property (nonatomic, strong) UIDatePicker* picker;
@property (nonatomic, copy) NSString* sheetTitle;
@property (nonatomic, assign) PebbleTimeChanged onChanged;
@property (nonatomic, assign) PebbleTimeClosed onClosed;
@property (nonatomic, assign) BOOL finished;
@end

static PebbleTimeSheet* pebbleCurrentSheet = nil;

// pebble's ink (#2B2A28) and sky-blue accent (#76B8E1).
static UIColor* PebbleInk(void) { return [UIColor colorWithRed:0x2B / 255.0 green:0x2A / 255.0 blue:0x28 / 255.0 alpha:1.0]; }
static UIColor* PebbleAccent(void) { return [UIColor colorWithRed:0x76 / 255.0 green:0xB8 / 255.0 blue:0xE1 / 255.0 alpha:1.0]; }

@implementation PebbleTimeSheet

- (void)viewDidLoad
{
    [super viewDidLoad];
    self.overrideUserInterfaceStyle = UIUserInterfaceStyleLight;
    self.view.backgroundColor = UIColor.whiteColor;

    UILabel* title = [[UILabel alloc] init];
    title.translatesAutoresizingMaskIntoConstraints = NO;
    title.text = self.sheetTitle;
    title.textColor = PebbleInk();
    title.font = [UIFont systemFontOfSize:22 weight:UIFontWeightSemibold];

    // "done" as on pebble's own sheet: ink on a sky-blue capsule.
    UIButtonConfiguration* look = [UIButtonConfiguration filledButtonConfiguration];
    look.title = @"done";
    look.baseBackgroundColor = PebbleAccent();
    look.baseForegroundColor = PebbleInk();
    look.cornerStyle = UIButtonConfigurationCornerStyleCapsule;
    look.contentInsets = NSDirectionalEdgeInsetsMake(7, 18, 7, 18);
    look.titleTextAttributesTransformer = ^NSDictionary<NSAttributedStringKey, id>* (NSDictionary<NSAttributedStringKey, id>* attributes) {
        NSMutableDictionary<NSAttributedStringKey, id>* styled = [attributes mutableCopy];
        styled[NSFontAttributeName] = [UIFont systemFontOfSize:18 weight:UIFontWeightSemibold];
        return styled;
    };
    UIButton* done = [UIButton buttonWithConfiguration:look primaryAction:nil];
    done.translatesAutoresizingMaskIntoConstraints = NO;
    [done addTarget:self action:@selector(donePressed) forControlEvents:UIControlEventTouchUpInside];

    self.picker.translatesAutoresizingMaskIntoConstraints = NO;
    [self.picker addTarget:self action:@selector(valueChanged) forControlEvents:UIControlEventValueChanged];

    [self.view addSubview:title];
    [self.view addSubview:done];
    [self.view addSubview:self.picker];

    UILayoutGuide* safe = self.view.safeAreaLayoutGuide;
    [NSLayoutConstraint activateConstraints:@[
        [title.leadingAnchor constraintEqualToAnchor:safe.leadingAnchor constant:22],
        [title.topAnchor constraintEqualToAnchor:safe.topAnchor constant:24],
        [done.trailingAnchor constraintEqualToAnchor:safe.trailingAnchor constant:-22],
        [done.centerYAnchor constraintEqualToAnchor:title.centerYAnchor],
        [self.picker.topAnchor constraintEqualToAnchor:title.bottomAnchor constant:12],
        [self.picker.centerXAnchor constraintEqualToAnchor:self.view.centerXAnchor],
        [self.picker.leadingAnchor constraintGreaterThanOrEqualToAnchor:safe.leadingAnchor constant:16],
        [self.picker.trailingAnchor constraintLessThanOrEqualToAnchor:safe.trailingAnchor constant:-16],
    ]];
}

- (void)valueChanged
{
    if (self.onChanged == NULL) return;
    NSDateComponents* parts = [[NSCalendar currentCalendar] components:(NSCalendarUnitHour | NSCalendarUnitMinute) fromDate:self.picker.date];
    self.onChanged((int)parts.hour, (int)parts.minute);
}

// The last time goes back, then Unity hears the sheet has gone (once, however it closed).
- (void)finish
{
    if (self.finished) return;
    self.finished = YES;
    [self valueChanged];
    PebbleTimeClosed closed = self.onClosed;
    self.onChanged = NULL;
    self.onClosed = NULL;
    if (pebbleCurrentSheet == self) pebbleCurrentSheet = nil;
    if (closed != NULL) closed();
}

- (void)donePressed
{
    [self finish];
    [self dismissViewControllerAnimated:YES completion:nil];
}

// Swiped down.
- (void)presentationControllerDidDismiss:(UIPresentationController*)presentationController
{
    [self finish];
}

@end

extern "C" void PebbleCloseTimePicker()
{
    PebbleTimeSheet* sheet = pebbleCurrentSheet;
    pebbleCurrentSheet = nil;
    if (sheet == nil) return;
    // Closed from Unity: no callbacks.
    sheet.finished = YES;
    sheet.onChanged = NULL;
    sheet.onClosed = NULL;
    if (sheet.presentingViewController != nil) [sheet dismissViewControllerAnimated:YES completion:nil];
}

extern "C" void PebbleShowTimePicker(const char* title, int hour, int minute, PebbleTimeChanged onChanged, PebbleTimeClosed onClosed)
{
    PebbleCloseTimePicker();

    UIDatePicker* picker = [[UIDatePicker alloc] init];
    picker.datePickerMode = UIDatePickerModeTime;
    picker.preferredDatePickerStyle = UIDatePickerStyleWheels;
    picker.minuteInterval = 1;
    NSCalendar* calendar = [NSCalendar currentCalendar];
    NSDateComponents* parts = [calendar components:(NSCalendarUnitYear | NSCalendarUnitMonth | NSCalendarUnitDay) fromDate:[NSDate date]];
    parts.hour = hour;
    parts.minute = minute;
    NSDate* start = [calendar dateFromComponents:parts];
    if (start != nil) picker.date = start;

    PebbleTimeSheet* sheet = [[PebbleTimeSheet alloc] init];
    sheet.picker = picker;
    sheet.sheetTitle = [NSString stringWithUTF8String:(title != NULL ? title : "")];
    sheet.onChanged = onChanged;
    sheet.onClosed = onClosed;
    sheet.modalPresentationStyle = UIModalPresentationPageSheet;

    UISheetPresentationController* presentation = sheet.sheetPresentationController;
    if (presentation != nil)
    {
        if (@available(iOS 16.0, *))
        {
            UISheetPresentationControllerDetent* fit = [UISheetPresentationControllerDetent customDetentWithIdentifier:@"pebble.time"
                resolver:^CGFloat(id<UISheetPresentationControllerDetentResolutionContext> context) { return 300.0; }];
            presentation.detents = @[ fit ];
        }
        else
        {
            presentation.detents = @[ [UISheetPresentationControllerDetent mediumDetent] ];
        }
        presentation.preferredCornerRadius = 22;
        presentation.delegate = sheet;
    }

    UIViewController* host = UnityGetGLViewController();
    while (host.presentedViewController != nil) host = host.presentedViewController;
    pebbleCurrentSheet = sheet;
    [host presentViewController:sheet animated:YES completion:nil];
}
