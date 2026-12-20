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
