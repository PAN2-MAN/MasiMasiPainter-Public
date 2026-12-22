#import <Foundation/Foundation.h>
#import <Photos/Photos.h>
#include <stdatomic.h>

static atomic_int state;
__attribute__((visibility("default"),used))
int MMPPhotoState(void) { return atomic_load(&state); }

__attribute__((visibility("default"),used))
void MMPExportPNG(const unsigned char *bytes,int length) {
    if (@available(iOS 14, *)) {
        if (![[NSBundle mainBundle] objectForInfoDictionaryKey:@"NSPhotoLibraryAddUsageDescription"]) {
            atomic_store(&state,-3); return;
        }
        atomic_store(&state,1);
        NSData *data=[NSData dataWithBytes:bytes length:length];
        [PHPhotoLibrary requestAuthorizationForAccessLevel:PHAccessLevelAddOnly handler:^(PHAuthorizationStatus status){
            if (status!=PHAuthorizationStatusAuthorized && status!=PHAuthorizationStatusLimited) {
                atomic_store(&state,-1); return;
            }
            [[PHPhotoLibrary sharedPhotoLibrary] performChanges:^{
                PHAssetCreationRequest *request=[PHAssetCreationRequest creationRequestForAsset];
                [request addResourceWithType:PHAssetResourceTypePhoto data:data options:nil];
            } completionHandler:^(BOOL ok,NSError *error){
                atomic_store(&state,ok?2:-2);
            }];
        }];
    } else { atomic_store(&state,-3); }
}

#import <UIKit/UIKit.h>
#import <UIKit/UIGestureRecognizerSubclass.h>
#include <math.h>
// Observe Pencil positions only. Never recognize, delay or cancel a Godot gesture.
typedef struct { double x,y,time; float degrees; } MMPPoint;
static MMPPoint samples[64];
static unsigned cursor;
@interface MMPRollObserver : UIGestureRecognizer
@end
@implementation MMPRollObserver
- (BOOL)canPreventGestureRecognizer:(UIGestureRecognizer *)other { return NO; }
- (BOOL)canBePreventedByGestureRecognizer:(UIGestureRecognizer *)other { return NO; }
- (void)record:(NSSet<UITouch *> *)touches {
    if (@available(iOS 17.5, *)) {
        for (UITouch *t in touches) {
            if (t.type != UITouchTypePencil) continue;
            CGPoint p=[t locationInView:self.view];
            CGSize s=self.view.bounds.size;
            if (s.width<=0 || s.height<=0) continue;
            double a=t.rollAngle;
            if (!isfinite(a)) continue;
            samples[cursor++%64]=(MMPPoint){p.x/s.width,p.y/s.height,t.timestamp,
                (float)fmod(fmod(a*180/M_PI,360)+360,360)};
        }
    }
}
- (void)touchesBegan:(NSSet *)t withEvent:(UIEvent *)e { cursor=0; [self record:t]; }
- (void)touchesMoved:(NSSet *)t withEvent:(UIEvent *)e { [self record:t]; }
- (void)touchesEnded:(NSSet *)t withEvent:(UIEvent *)e { [self record:t]; self.state=UIGestureRecognizerStateFailed; }
- (void)touchesCancelled:(NSSet *)t withEvent:(UIEvent *)e { cursor=0; self.state=UIGestureRecognizerStateFailed; }
@end
static MMPRollObserver *observer;
__attribute__((visibility("default"),used))
int MMPInstallRoll(void) {
    if (![NSThread isMainThread]) return 0;
    if (@available(iOS 17.5,*)) {
        if (observer.view.window) return 1;
        for (UIScene *scene in UIApplication.sharedApplication.connectedScenes) {
            if (![scene isKindOfClass:UIWindowScene.class] || scene.activationState!=UISceneActivationStateForegroundActive) continue;
            for (UIWindow *window in ((UIWindowScene *)scene).windows) if (window.isKeyWindow) {
                observer=[[MMPRollObserver alloc] initWithTarget:nil action:NULL];
                observer.allowedTouchTypes=@[@(UITouchTypePencil)];
                observer.delaysTouchesBegan=NO; observer.delaysTouchesEnded=NO; observer.cancelsTouchesInView=NO;
                [window addGestureRecognizer:observer]; cursor=0; return 1;
            }
        }
    }
    return 0;
}
__attribute__((visibility("default"),used))
float MMPReadRoll(float x,float y) {
    if (![NSThread isMainThread] || !observer.view.window) return -1;
    double now=NSProcessInfo.processInfo.systemUptime;
    for(unsigned i=0;i<cursor && i<64;i++){
        MMPPoint *p=&samples[(cursor-1-i)%64];
        if(p->time>0 && fabs(now-p->time)<0.10 && fabs(x-p->x)<0.001 && fabs(y-p->y)<0.001){
            p->time=0; return p->degrees;
        }
    }
    return -1;
}
